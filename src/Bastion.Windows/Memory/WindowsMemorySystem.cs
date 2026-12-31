using System.Collections.Concurrent;
using System.ComponentModel;
using System.Diagnostics;
using System.Runtime.InteropServices;
using Bastion.Core.Interfaces;
using Bastion.Core.Models;
using Microsoft.Win32.SafeHandles;
using Windows.Win32;
using Windows.Win32.Foundation;
using Windows.Win32.Graphics.Dwm;
using Windows.Win32.System.Diagnostics.ToolHelp;
using Windows.Win32.System.ProcessStatus;
using Windows.Win32.System.SystemInformation;
using Windows.Win32.System.Threading;
using Windows.Win32.UI.WindowsAndMessaging;

namespace Bastion.Windows.Memory;

/// <summary>
/// Physical memory from GlobalMemoryStatusEx and GetPerformanceInfo, each process's private
/// working set (Task Manager's Memory column) from GetProcessMemoryInfo, and EmptyWorkingSet
/// to trim. A process is trimmed or ended only when its start time still matches the one
/// read, so a new process that reused the id is left alone.
/// </summary>
public sealed unsafe class WindowsMemorySystem : IMemorySystem
{
    #region Constants
    private const int ImagePathLength = 32768;
    private const uint EndedExitCode = 1;
    private const PROCESS_ACCESS_RIGHTS ReadRights = PROCESS_ACCESS_RIGHTS.PROCESS_QUERY_LIMITED_INFORMATION;
    private const PROCESS_ACCESS_RIGHTS TrimRights = PROCESS_ACCESS_RIGHTS.PROCESS_QUERY_LIMITED_INFORMATION | PROCESS_ACCESS_RIGHTS.PROCESS_SET_QUOTA;
    private const PROCESS_ACCESS_RIGHTS EndRights = PROCESS_ACCESS_RIGHTS.PROCESS_QUERY_LIMITED_INFORMATION | PROCESS_ACCESS_RIGHTS.PROCESS_TERMINATE;
    #endregion

    #region Fields
    private readonly ConcurrentDictionary<string, string?> descriptions = new ConcurrentDictionary<string, string?>(StringComparer.OrdinalIgnoreCase);
    #endregion

    #region Properties
    public int CurrentProcessId
    {
        get
        {
            return Environment.ProcessId;
        }
    }

    public int CurrentSessionId
    {
        get
        {
            return SessionOf(Environment.ProcessId);
        }
    }

    public string WindowsFolder
    {
        get
        {
            return Environment.GetFolderPath(Environment.SpecialFolder.Windows);
        }
    }
    #endregion

    #region Public Methods
    public MemoryStatus ReadStatus()
    {
        MEMORYSTATUSEX status = new MEMORYSTATUSEX { dwLength = (uint)sizeof(MEMORYSTATUSEX) };
        if (!PInvoke.GlobalMemoryStatusEx(ref status))
            throw new Win32Exception(Marshal.GetLastWin32Error());

        long cached = 0;
        PERFORMANCE_INFORMATION performance = new PERFORMANCE_INFORMATION { cb = (uint)sizeof(PERFORMANCE_INFORMATION) };
        if (PInvoke.GetPerformanceInfo(&performance, performance.cb))
            cached = (long)((ulong)performance.SystemCache * (ulong)performance.PageSize);

        return new MemoryStatus { TotalBytes = (long)status.ullTotalPhys, AvailableBytes = (long)status.ullAvailPhys, CachedBytes = Math.Min(cached, (long)status.ullAvailPhys) };
    }

    public IReadOnlyList<ProcessMemory> ListProcesses()
    {
        HashSet<int> withWindows = ProcessesWithWindows();
        List<ProcessMemory> processes = [];
        using SafeFileHandle snapshot = PInvoke.CreateToolhelp32Snapshot_SafeHandle(CREATE_TOOLHELP_SNAPSHOT_FLAGS.TH32CS_SNAPPROCESS, 0);
        if (snapshot.IsInvalid)
            return processes;

        PROCESSENTRY32W entry = new PROCESSENTRY32W { dwSize = (uint)sizeof(PROCESSENTRY32W) };
        if (!PInvoke.Process32FirstW(snapshot, ref entry))
            return processes;

        do
        {
            int processId = (int)entry.th32ProcessID;
            processes.Add(Read(processId, entry.szExeFile.ToString(), withWindows.Contains(processId)));
        }
        while (PInvoke.Process32NextW(snapshot, ref entry));

        return processes;
    }

    public int ForegroundProcessId()
    {
        HWND window = PInvoke.GetForegroundWindow();
        if (window.IsNull)
            return 0;

        uint owner;
        return PInvoke.GetWindowThreadProcessId(window, &owner) != 0 ? (int)owner : 0;
    }

    public bool Trim(int processId, long startTime)
    {
        using SafeFileHandle? handle = OpenMatching(processId, startTime, TrimRights);
        return handle != null && PInvoke.EmptyWorkingSet((HANDLE)handle.DangerousGetHandle());
    }

    public bool Terminate(int processId, long startTime)
    {
        using SafeFileHandle? handle = OpenMatching(processId, startTime, EndRights);
        return handle != null && PInvoke.TerminateProcess(handle, EndedExitCode);
    }
    #endregion

    #region Private Methods
    private ProcessMemory Read(int processId, string name, bool hasWindow)
    {
        using SafeFileHandle? handle = Open(processId, ReadRights);
        if (handle == null)
            return new ProcessMemory { ProcessId = processId, Name = name, SessionId = SessionOf(processId), HasWindow = hasWindow };

        string? path = ReadImagePath(handle);
        return new ProcessMemory
        {
            ProcessId = processId,
            Name = name,
            Path = path,
            Description = path == null ? null : descriptions.GetOrAdd(path, ReadDescription),
            StartTime = ReadStartTime(handle),
            SessionId = SessionOf(processId),
            PrivateBytes = ReadPrivateBytes(handle),
            HasWindow = hasWindow
        };
    }
    #endregion

    #region Static Methods
    /// <summary>
    /// Processes that show a window a person can see: visible, not owned by another window,
    /// with a title, and not hidden by Windows as a suspended Store app is.
    /// </summary>
    private static HashSet<int> ProcessesWithWindows()
    {
        HashSet<int> owners = [];
        PInvoke.EnumWindows((window, _) =>
        {
            uint owner;
            if (PInvoke.GetWindowThreadProcessId(window, &owner) != 0 && PInvoke.IsWindowVisible(window) && PInvoke.GetWindow(window, GET_WINDOW_CMD.GW_OWNER).IsNull && PInvoke.GetWindowTextLength(window) > 0 && !IsCloaked(window))
                owners.Add((int)owner);
            return true;
        }, default);
        return owners;
    }

    private static bool IsCloaked(HWND window)
    {
        uint cloaked = 0;
        return PInvoke.DwmGetWindowAttribute(window, DWMWINDOWATTRIBUTE.DWMWA_CLOAKED, &cloaked, sizeof(uint)).Succeeded && cloaked != 0;
    }

    private static long ReadPrivateBytes(SafeFileHandle process)
    {
        MemoryCountersEx2 counters = new MemoryCountersEx2 { Size = (uint)sizeof(MemoryCountersEx2) };
        if (!PInvoke.GetProcessMemoryInfo((HANDLE)process.DangerousGetHandle(), (PROCESS_MEMORY_COUNTERS*)&counters, counters.Size))
            return 0;
        return (long)counters.PrivateWorkingSetSize;
    }

    private static string? ReadDescription(string path)
    {
        try
        {
            string? description = FileVersionInfo.GetVersionInfo(path).FileDescription;
            return string.IsNullOrWhiteSpace(description) ? null : description.Trim();
        }
        catch (Exception exception) when (exception is FileNotFoundException or IOException or UnauthorizedAccessException)
        {
            return null;
        }
    }

    private static SafeFileHandle? OpenMatching(int processId, long startTime, PROCESS_ACCESS_RIGHTS rights)
    {
        SafeFileHandle? handle = Open(processId, rights);
        if (handle == null)
            return null;
        if (startTime != 0 && ReadStartTime(handle) == startTime)
            return handle;

        handle.Dispose();
        return null;
    }

    private static SafeFileHandle? Open(int processId, PROCESS_ACCESS_RIGHTS rights)
    {
        if (processId <= 0)
            return null;

        SafeFileHandle handle = PInvoke.OpenProcess_SafeHandle(rights, false, (uint)processId);
        if (handle.IsInvalid)
        {
            handle.Dispose();
            return null;
        }

        return handle;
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
        return (long)(((ulong)(uint)creation.dwHighDateTime << 32) | (uint)creation.dwLowDateTime);
    }
    #endregion

    /// <summary>
    /// PROCESS_MEMORY_COUNTERS_EX2, which adds the private working set: the memory only this
    /// process uses, without what it shares with others.
    /// </summary>
    [StructLayout(LayoutKind.Sequential)]
    private struct MemoryCountersEx2
    {
        public uint Size;
        public uint PageFaultCount;
        public nuint PeakWorkingSetSize;
        public nuint WorkingSetSize;
        public nuint QuotaPeakPagedPoolUsage;
        public nuint QuotaPagedPoolUsage;
        public nuint QuotaPeakNonPagedPoolUsage;
        public nuint QuotaNonPagedPoolUsage;
        public nuint PagefileUsage;
        public nuint PeakPagefileUsage;
        public nuint PrivateUsage;
        public nuint PrivateWorkingSetSize;
        public ulong SharedCommitUsage;
    }
}
