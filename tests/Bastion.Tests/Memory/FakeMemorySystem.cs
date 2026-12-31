using Bastion.Core.Interfaces;
using Bastion.Core.Models;

namespace Bastion.Tests.Memory;

/// <summary>
/// A machine's memory for the Memory page's tests. Each trim gives back the memory set in
/// <see cref="FreedPerTrim"/>, and every trim and end is recorded with the start time it
/// was given.
/// </summary>
public sealed class FakeMemorySystem : IMemorySystem
{
    #region Constants
    public const long Megabyte = 1L << 20;
    public const long Gigabyte = 1L << 30;
    #endregion

    #region Properties
    public int CurrentProcessId { get; set; } = 500;

    public int CurrentSessionId { get; set; } = 1;

    public string WindowsFolder { get; set; } = @"C:\Windows";

    public int Foreground { get; set; }

    public long TotalBytes { get; set; } = 16 * Gigabyte;

    public long AvailableBytes { get; set; } = 4 * Gigabyte;

    public long FreedPerTrim { get; set; } = 100 * Megabyte;

    public List<ProcessMemory> Processes { get; } = [];

    public List<int> Trimmed { get; } = [];

    public List<(int ProcessId, long StartTime)> Ended { get; } = [];

    public bool RefuseEnd { get; set; }
    #endregion

    #region Public Methods
    public MemoryStatus ReadStatus()
    {
        return new MemoryStatus { TotalBytes = TotalBytes, AvailableBytes = AvailableBytes, CachedBytes = Gigabyte };
    }

    public IReadOnlyList<ProcessMemory> ListProcesses()
    {
        return Processes.ToList();
    }

    public int ForegroundProcessId()
    {
        return Foreground;
    }

    public bool Trim(int processId, long startTime)
    {
        Trimmed.Add(processId);
        AvailableBytes += FreedPerTrim;
        return true;
    }

    public bool Terminate(int processId, long startTime)
    {
        if (RefuseEnd)
            return false;

        Ended.Add((processId, startTime));
        Processes.RemoveAll(process => process.ProcessId == processId && process.StartTime == startTime);
        return true;
    }

    public ProcessMemory Add(int processId, string path, long megabytes, bool hasWindow = false, string? description = null, int session = 1)
    {
        ProcessMemory process = new ProcessMemory { ProcessId = processId, StartTime = 1000 + processId, SessionId = session, Name = System.IO.Path.GetFileName(path), Path = path, Description = description, PrivateBytes = megabytes * Megabyte, HasWindow = hasWindow };
        Processes.Add(process);
        return process;
    }
    #endregion
}
