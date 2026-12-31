namespace Bastion.Core.Models;

/// <summary>
/// One running process and the memory only it uses, the same figure Task Manager shows in
/// its Memory column.
/// </summary>
public sealed class ProcessMemory
{
    #region Properties
    public required int ProcessId { get; init; }

    public long StartTime { get; init; }

    public int SessionId { get; init; }

    public required string Name { get; init; }

    public string? Path { get; init; }

    /// <summary>
    /// The program's own name from its file, such as Microsoft Edge for msedge.exe.
    /// </summary>
    public string? Description { get; init; }

    public long PrivateBytes { get; init; }

    /// <summary>
    /// True when the process shows a window on the desktop, so it can be asked to close.
    /// </summary>
    public bool HasWindow { get; init; }
    #endregion
}
