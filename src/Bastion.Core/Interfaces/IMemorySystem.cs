using Bastion.Core.Models;

namespace Bastion.Core.Interfaces;

/// <summary>
/// Reads physical memory and the processes using it, and asks a process to give back
/// memory it is not using. Ending a process needs its start time, so a new process that
/// was given the same id is never ended by mistake.
/// </summary>
public interface IMemorySystem
{
    public int CurrentProcessId { get; }

    public int CurrentSessionId { get; }

    public string WindowsFolder { get; }

    public MemoryStatus ReadStatus();

    public IReadOnlyList<ProcessMemory> ListProcesses();

    public int ForegroundProcessId();

    public bool Trim(int processId, long startTime);

    public bool Terminate(int processId, long startTime);
}
