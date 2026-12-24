using System.Runtime.InteropServices;
using Bastion.Windows.Cleaning;
using Microsoft.Win32.SafeHandles;
using Windows.Win32;
using Windows.Win32.Foundation;
using Windows.Win32.Storage.FileSystem;
using Windows.Win32.System.Threading;

namespace Bastion.Windows.Unlock;

/// <summary>
/// Finds processes with an open handle to a file, or to anything inside a folder, by
/// listing every handle in the system. It catches what the Restart Manager misses, such as
/// a folder held open or a file opened by a program the Restart Manager does not track.
///
/// Only handles to file objects are looked at. Each one is copied into this process and
/// asked for its path on a worker thread, because asking can block for as long as another
/// program waits on that handle: a folder watched for changes answers only when the folder
/// changes, which may be never. A worker that does not answer within
/// <see cref="QueryLimit"/> is left behind and a new one takes over. This runs only in the
/// helper process (Bastion.Agent --find-holders), which the app ends if it takes too long,
/// so a stuck worker never stays behind in the app.
/// </summary>
internal static unsafe partial class OpenHandleScanner
{
    #region Constants
    private const int SystemExtendedHandleInformation = 64;
    private const int InfoLengthMismatch = unchecked((int)0xC0000004);
    private const int LargestBuffer = 512 * 1024 * 1024;
    private const uint DuplicateSameAccess = 0x00000002;
    private const int ProgressEvery = 2000;
    private const int MostStuckQueries = 8;
    #endregion

    #region Static Fields
    internal static readonly TimeSpan QueryLimit = TimeSpan.FromMilliseconds(250);
    #endregion

    #region Static Methods
    /// <summary>
    /// The process numbers holding the path, except this process's own. The scan is complete
    /// when every file handle was asked; it stops early when the time is up, when it is
    /// cancelled or when too many handles never answer.
    /// </summary>
    internal static HandleScanResult Find(string finalPath, bool isFolder, TimeSpan timeLimit, Action progress, CancellationToken cancellationToken)
    {
        HashSet<int> holders = [];
        using SafeFileHandle probe = OpenProbe();
        byte[]? buffer = ReadHandleTable();

        if (buffer == null)
            return new HandleScanResult(holders, false);

        int ownId = (int)PInvoke.GetCurrentProcessId();
        DateTime deadline = DateTime.UtcNow + timeLimit;
        string target = finalPath.TrimEnd('\\');
        Dictionary<int, SafeFileHandle?> processes = [];
        NameWorker worker = new NameWorker();
        int stuck = 0;
        bool complete = true;

        try
        {
            fixed (byte* table = buffer)
            {
                long count = (long)*(nuint*)table;
                HandleEntry* entries = (HandleEntry*)(table + (2 * sizeof(nuint)));
                int fileType = FileTypeIndex(entries, count, ownId, probe);

                for (long index = 0; index < count; index++)
                {
                    if (index % ProgressEvery == 0)
                        progress();

                    if (cancellationToken.IsCancellationRequested || DateTime.UtcNow > deadline)
                    {
                        complete = false;
                        break;
                    }

                    HandleEntry entry = entries[index];
                    int processId = (int)entry.UniqueProcessId;

                    if (processId == ownId || processId <= 4 || holders.Contains(processId))
                        continue;

                    if (fileType >= 0 && entry.ObjectTypeIndex != fileType)
                        continue;

                    SafeFileHandle? process = OpenForDuplicate(processes, processId);

                    if (process == null)
                        continue;

                    SafeFileHandle? copy = Duplicate(process, entry.HandleValue);

                    if (copy == null)
                        continue;

                    if (!worker.TryAsk(copy, QueryLimit, out string? path))
                    {
                        // The worker keeps the copy; it is released when this process ends.
                        worker = new NameWorker();

                        if (++stuck >= MostStuckQueries)
                        {
                            complete = false;
                            break;
                        }

                        continue;
                    }

                    if (path != null && Matches(path, target, isFolder))
                        holders.Add(processId);
                }
            }
        }
        finally
        {
            worker.Stop();

            foreach (SafeFileHandle? process in processes.Values)
                process?.Dispose();
        }

        return new HandleScanResult(holders, complete);
    }

    private static bool Matches(string path, string target, bool isFolder)
    {
        if (string.Equals(path, target, StringComparison.OrdinalIgnoreCase))
            return true;

        return isFolder && path.StartsWith(target + "\\", StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>
    /// A file handle of this process, so the handle table shows which type number files have.
    /// </summary>
    private static SafeFileHandle OpenProbe()
    {
        return File.OpenHandle(Environment.ProcessPath ?? typeof(OpenHandleScanner).Assembly.Location, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
    }

    /// <summary>
    /// The handle type number of files, read from this process's own probe handle; -1 when it
    /// can't be found, and then every handle is looked at.
    /// </summary>
    private static int FileTypeIndex(HandleEntry* entries, long count, int ownId, SafeFileHandle probe)
    {
        nuint probeValue = (nuint)probe.DangerousGetHandle();

        for (long index = 0; index < count; index++)
        {
            if ((int)entries[index].UniqueProcessId == ownId && entries[index].HandleValue == probeValue)
                return entries[index].ObjectTypeIndex;
        }

        return -1;
    }

    private static SafeFileHandle? OpenForDuplicate(Dictionary<int, SafeFileHandle?> processes, int processId)
    {
        if (processes.TryGetValue(processId, out SafeFileHandle? existing))
            return existing;

        SafeFileHandle opened = PInvoke.OpenProcess_SafeHandle(PROCESS_ACCESS_RIGHTS.PROCESS_DUP_HANDLE, false, (uint)processId);
        SafeFileHandle? usable = opened.IsInvalid ? null : opened;

        if (usable == null)
            opened.Dispose();

        processes[processId] = usable;
        return usable;
    }

    private static SafeFileHandle? Duplicate(SafeFileHandle process, nuint handleValue)
    {
        HANDLE copy;
        HANDLE own = PInvoke.GetCurrentProcess();

        if (!PInvoke.DuplicateHandle((HANDLE)process.DangerousGetHandle(), (HANDLE)(nint)handleValue, own, &copy, 0, false, (DUPLICATE_HANDLE_OPTIONS)DuplicateSameAccess))
            return null;

        return new SafeFileHandle(copy, true);
    }

    /// <summary>
    /// The path of a copied handle when it is a file on disk; null for pipes, devices and
    /// anything that can't be read. This is the call that can block.
    /// </summary>
    private static string? PathOf(SafeFileHandle copy)
    {
        if (PInvoke.GetFileType(copy) != FILE_TYPE.FILE_TYPE_DISK)
            return null;

        try
        {
            return FinalPath.Of(copy);
        }
        catch (IOException)
        {
            return null;
        }
    }

    private static byte[]? ReadHandleTable()
    {
        int length = 4 * 1024 * 1024;

        while (length <= LargestBuffer)
        {
            byte[] buffer = new byte[length];
            int status;
            int returned;

            fixed (byte* pointer = buffer)
            {
                status = NtQuerySystemInformation(SystemExtendedHandleInformation, pointer, length, &returned);
            }

            if (status == 0)
                return buffer;

            if (status != InfoLengthMismatch)
                return null;

            length = Math.Max(length * 2, returned + (1024 * 1024));
        }

        return null;
    }

    [LibraryImport("ntdll.dll")]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    private static partial int NtQuerySystemInformation(int informationClass, void* information, int length, int* returnedLength);
    #endregion

    /// <summary>
    /// SYSTEM_HANDLE_TABLE_ENTRY_INFO_EX.
    /// </summary>
    [StructLayout(LayoutKind.Sequential)]
    private struct HandleEntry
    {
        public nint Object;
        public nuint UniqueProcessId;
        public nuint HandleValue;
        public uint GrantedAccess;
        public ushort CreatorBackTraceIndex;
        public ushort ObjectTypeIndex;
        public uint HandleAttributes;
        public uint Reserved;
    }

    /// <summary>
    /// One background thread that asks a copied handle for its path. When it does not answer
    /// in time it is given up: it stays blocked until the other program's wait ends or this
    /// process exits, and the scan goes on with a new worker.
    /// </summary>
    private sealed class NameWorker
    {
        #region Fields
        private readonly object gate = new object();
        private SafeFileHandle? question;
        private string? answer;
        private bool hasAnswer;
        private bool stopping;
        #endregion

        public NameWorker()
        {
            Thread thread = new Thread(Run) { IsBackground = true, Name = "Bastion handle query" };
            thread.Start();
        }

        #region Public Methods
        public bool TryAsk(SafeFileHandle copy, TimeSpan limit, out string? path)
        {
            long end = Environment.TickCount64 + (long)limit.TotalMilliseconds;

            lock (gate)
            {
                question = copy;
                hasAnswer = false;
                Monitor.PulseAll(gate);

                while (!hasAnswer)
                {
                    long left = end - Environment.TickCount64;

                    if (left <= 0)
                    {
                        path = null;
                        return false;
                    }

                    Monitor.Wait(gate, (int)left);
                }

                path = answer;
                return true;
            }
        }

        public void Stop()
        {
            lock (gate)
            {
                stopping = true;
                Monitor.PulseAll(gate);
            }
        }
        #endregion

        #region Private Methods
        private void Run()
        {
            while (true)
            {
                SafeFileHandle copy;

                lock (gate)
                {
                    while (question == null && !stopping)
                        Monitor.Wait(gate);

                    if (stopping)
                        return;

                    copy = question!;
                    question = null;
                }

                string? path;

                using (copy)
                {
                    path = PathOf(copy);
                }

                lock (gate)
                {
                    answer = path;
                    hasAnswer = true;
                    Monitor.PulseAll(gate);
                }
            }
        }
        #endregion
    }
}

/// <summary>
/// The processes found holding a path, and whether every handle was looked at.
/// </summary>
internal sealed record HandleScanResult(IReadOnlySet<int> Holders, bool IsComplete);
