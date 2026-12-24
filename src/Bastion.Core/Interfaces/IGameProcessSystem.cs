using Bastion.Core.Models;

namespace Bastion.Core.Interfaces;

/// <summary>
/// How game sessions see and change other programs. Reading opens a process with limited
/// query access only; changing adds only the set-information rights. Nothing here reads or
/// writes another program's memory, and every change names the process by id and start
/// time, so a later process that reuses the id is never touched.
/// </summary>
public interface IGameProcessSystem
{
    public int CurrentProcessId { get; }

    public int ProcessorCount { get; }

    /// <summary>
    /// Lists running processes. With usage, each also carries its processor time and disk
    /// bytes so far.
    /// </summary>
    public IReadOnlyList<ProcessSnapshot> List(bool withUsage);

    /// <summary>
    /// Describes one process, or null when it has ended or cannot be read.
    /// </summary>
    public ProcessSnapshot? Describe(int processId);

    public bool IsRunning(int processId, long startTime);

    /// <summary>
    /// Reads the process's scheduling state, or null when it cannot be opened or is a
    /// different process now.
    /// </summary>
    public ProcessTuning? ReadTuning(int processId, long startTime);

    public bool SetPriority(int processId, long startTime, int priorityClass);

    public bool SetThrottling(int processId, long startTime, uint control, uint state);

    /// <summary>
    /// Sets the process's default CPU sets; an empty list lets it run on any core again.
    /// </summary>
    public bool SetCpuSets(int processId, long startTime, IReadOnlyList<uint> cpuSets);
}
