namespace Bastion.Core.Models;

/// <summary>
/// One running process as Bastion sees it: read with limited query access only.
/// </summary>
public sealed class ProcessSnapshot
{
    #region Properties
    public required int ProcessId { get; init; }

    public int ParentProcessId { get; init; }

    /// <summary>
    /// The Windows session the process runs in; sessions only touch the game's own session.
    /// </summary>
    public int SessionId { get; init; }

    public required string Name { get; init; }

    /// <summary>
    /// The program's full path, or null when it could not be read.
    /// </summary>
    public string? Path { get; init; }

    /// <summary>
    /// When the process started, as a file time; with the id it tells a process from a later
    /// one that reuses the id. Zero when it could not be read.
    /// </summary>
    public long StartTime { get; init; }

    /// <summary>
    /// The processor time used so far, or null when it was not read.
    /// </summary>
    public TimeSpan? ProcessorTime { get; init; }

    /// <summary>
    /// Bytes read and written so far, or null when it was not read.
    /// </summary>
    public long? DiskBytes { get; init; }
    #endregion
}
