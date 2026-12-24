namespace Bastion.Core.Models;

/// <summary>
/// Running totals of a disk map walk, reported at intervals and once at the end.
/// </summary>
public sealed class DiskMapProgress
{
    #region Properties
    /// <summary>
    /// Folders read so far.
    /// </summary>
    public long FoldersScanned { get; init; }

    /// <summary>
    /// Files counted so far.
    /// </summary>
    public long FilesScanned { get; init; }

    /// <summary>
    /// Logical size counted so far, in bytes.
    /// </summary>
    public long LogicalSize { get; init; }

    /// <summary>
    /// Allocated size counted so far, in bytes.
    /// </summary>
    public long AllocatedSize { get; init; }

    /// <summary>
    /// Folders that could not be read so far.
    /// </summary>
    public long UnreadableFolderCount { get; init; }

    /// <summary>
    /// Time since the walk started.
    /// </summary>
    public TimeSpan Elapsed { get; init; }
    #endregion
}
