using System.Runtime.InteropServices;
using Bastion.Core.Interfaces;
using Bastion.Core.Models;
using Microsoft.Win32.SafeHandles;
using Windows.Win32;
using Windows.Win32.Foundation;
using Windows.Win32.System.Diagnostics.ToolHelp;
using Windows.Win32.System.Threading;

namespace Bastion.Windows.Gaming;

/// <summary>
/// Lists processes from a Toolhelp snapshot, which opens no process, and reads and changes
/// them through <see cref="GameProcessAccess"/> only. Before each change the process's start
/// time is checked on the same handle, so a process that reused the id is never touched.
/// </summary>
public sealed unsafe class WindowsGameProcessSystem : IGameProcessSystem
{
    #region Constants
    private const int ImagePathLength = 32768;
    private const int MaximumCpuSets = 1024;
    #endregion

    #region Properties
    public int CurrentProcessId
    {
        get
        {
            return Environment.ProcessId;
        }
    }

    public int ProcessorCount
    {
        get
        {
            return Environment.ProcessorCount;
        }
    }
    #endregion

    #region Public Methods
    public IReadOnlyList<ProcessSnapshot> List(bool withUsage)
    {
        List<ProcessSnapshot> processes = [];
        using SafeFileHandle snapshot = PInvoke.CreateToolhelp32Snapshot_SafeHandle(CREATE_TOOLHELP_SNAPSHOT_FLAGS.TH32CS_SNAPPROCESS, 0);
        if (snapshot.IsInvalid)
            return processes;

        PROCESSENTRY32W entry = new PROCESSENTRY32W { dwSize = (uint)sizeof(PROCESSENTRY32W) };
        if (!PInvoke.Process32FirstW(snapshot, ref entry))
            return processes;

        do
        {
            processes.Add(Read((int)entry.th32ProcessID, (int)entry.th32ParentProcessID, entry.szExeFile.ToString(), withUsage));
        }
        while (PInvoke.Process32NextW(snapshot, ref entry));

        return processes;
    }

    public ProcessSnapshot? Describe(int processId)
    {
        using SafeFileHandle? handle = GameProcessAccess.OpenToRead(processId);
        if (handle == null)
            return null;

        string? path = ReadImagePath(handle);
        return new ProcessSnapshot { ProcessId = processId, SessionId = SessionOf(processId), Name = path == null ? string.Empty : Path.GetFileName(path), Path = path, StartTime = ReadStartTime(handle) };
    }

    public bool IsRunning(int processId, long startTime)
    {
        using SafeFileHandle? handle = GameProcessAccess.OpenToRead(processId);
        if (handle == null || ReadStartTime(handle) != startTime)
            return false;

        return PInvoke.GetExitCodeProcess(handle, out uint exitCode) && exitCode == (uint)NTSTATUS.STILL_ACTIVE;
    }

    public ProcessTuning? ReadTuning(int processId, long startTime)
    {
        using SafeFileHandle? handle = OpenMatching(processId, startTime);
        if (handle == null)
            return null;

        uint priority = PInvoke.GetPriorityClass(handle);
        if (priority == 0)
            return null;

        PROCESS_POWER_THROTTLING_STATE throttling = new PROCESS_POWER_THROTTLING_STATE { Version = PInvoke.PROCESS_POWER_THROTTLING_CURRENT_VERSION };
        bool readThrottling = PInvoke.GetProcessInformation((HANDLE)handle.DangerousGetHandle(), PROCESS_INFORMATION_CLASS.ProcessPowerThrottling, &throttling, (uint)sizeof(PROCESS_POWER_THROTTLING_STATE));

        return new ProcessTuning
        {
            PriorityClass = (int)priority,
            ThrottleControl = readThrottling ? throttling.ControlMask : 0,
            ThrottleState = readThrottling ? throttling.StateMask : 0,
            CpuSets = ReadCpuSets(handle),
            IsCritical = PInvoke.IsProcessCritical(handle, out BOOL critical) && critical
        };
    }

    public bool SetPriority(int processId, long startTime, int priorityClass)
    {
        using SafeFileHandle? handle = OpenMatching(processId, startTime);
        return handle != null && PInvoke.SetPriorityClass(handle, (PROCESS_CREATION_FLAGS)(uint)priorityClass);
    }

    public bool SetThrottling(int processId, long startTime, uint control, uint state)
    {
        using SafeFileHandle? handle = OpenMatching(processId, startTime);
        if (handle == null)
            return false;

        PROCESS_POWER_THROTTLING_STATE throttling = new PROCESS_POWER_THROTTLING_STATE { Version = PInvoke.PROCESS_POWER_THROTTLING_CURRENT_VERSION, ControlMask = control, StateMask = state };
        return PInvoke.SetProcessInformation((HANDLE)handle.DangerousGetHandle(), PROCESS_INFORMATION_CLASS.ProcessPowerThrottling, &throttling, (uint)sizeof(PROCESS_POWER_THROTTLING_STATE));
    }

    public bool SetCpuSets(int processId, long startTime, IReadOnlyList<uint> cpuSets)
    {
        using SafeFileHandle? handle = OpenMatching(processId, startTime);
        if (handle == null)
            return false;

        uint[] ids = cpuSets.ToArray();
        fixed (uint* first = ids)
        {
            return PInvoke.SetProcessDefaultCpuSets((HANDLE)handle.DangerousGetHandle(), ids.Length == 0 ? null : first, (uint)ids.Length);
        }
    }
    #endregion

    #region Static Methods
    private static ProcessSnapshot Read(int processId, int parentId, string name, bool withUsage)
    {
        using SafeFileHandle? handle = GameProcessAccess.OpenToRead(processId);
        if (handle == null)
            return new ProcessSnapshot { ProcessId = processId, ParentProcessId = parentId, SessionId = SessionOf(processId), Name = name };

        TimeSpan? processorTime = null;
        long? diskBytes = null;
        if (withUsage)
        {
            if (PInvoke.GetProcessTimes(handle, out global::System.Runtime.InteropServices.ComTypes.FILETIME _, out _, out global::System.Runtime.InteropServices.ComTypes.FILETIME kernel, out global::System.Runtime.InteropServices.ComTypes.FILETIME user))
                processorTime = TimeSpan.FromTicks(ToLong(kernel) + ToLong(user));
            if (PInvoke.GetProcessIoCounters(handle, out IO_COUNTERS counters))
                diskBytes = (long)(counters.ReadTransferCount + counters.WriteTransferCount);
        }

        return new ProcessSnapshot { ProcessId = processId, ParentProcessId = parentId, SessionId = SessionOf(processId), Name = name, Path = ReadImagePath(handle), StartTime = ReadStartTime(handle), ProcessorTime = processorTime, DiskBytes = diskBytes };
    }

    private static SafeFileHandle? OpenMatching(int processId, long startTime)
    {
        SafeFileHandle? handle = GameProcessAccess.OpenToChange(processId);
        if (handle == null)
            return null;
        if (ReadStartTime(handle) == startTime)
            return handle;

        handle.Dispose();
        return null;
    }

    private static int SessionOf(int processId)
    {
        return PInvoke.ProcessIdToSessionId((uint)processId, out uint session) ? (int)session : -1;
    }

    private static string? ReadImagePath(SafeFileHandle process)
    {
        char[] buffer = new char[ImagePathLength];
        uint length = ImagePathLength;
        if (!PInvoke.QueryFullProcessImageName(process, PROCESS_NAME_FORMAT.PROCESS_NAME_WIN32, buffer, ref length))
            return null;
        return new string(buffer, 0, (int)length);
    }

    private static long ReadStartTime(SafeFileHandle process)
    {
        if (!PInvoke.GetProcessTimes(process, out global::System.Runtime.InteropServices.ComTypes.FILETIME creation, out _, out _, out _))
            return 0;
        return ToLong(creation);
    }

    private static List<uint> ReadCpuSets(SafeFileHandle process)
    {
        uint[] ids = new uint[MaximumCpuSets];
        uint count;
        fixed (uint* first = ids)
        {
            if (!PInvoke.GetProcessDefaultCpuSets((HANDLE)process.DangerousGetHandle(), first, (uint)ids.Length, &count))
                return [];
        }

        return ids.Take((int)count).ToList();
    }

    private static long ToLong(global::System.Runtime.InteropServices.ComTypes.FILETIME time)
    {
        return (long)(((ulong)(uint)time.dwHighDateTime << 32) | (uint)time.dwLowDateTime);
    }
    #endregion
}
