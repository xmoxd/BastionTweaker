namespace Bastion.Core.Models;

/// <summary>
/// A folder in a disk map with the totals of everything below it.
/// </summary>
public sealed class DiskMapNode
{
    #region Properties
    /// <summary>
    /// Full path of the folder.
    /// </summary>
    public required string Path { get; init; }

    /// <summary>
    /// Levels below the root of the walk; the root is zero.
    /// </summary>
    public int Depth { get; init; }

    /// <summary>
    /// Sum of the file lengths below the folder, in bytes.
    /// </summary>
    public long LogicalSize { get; init; }

    /// <summary>
    /// Clusters allocated to the files below the folder, in bytes.
    /// </summary>
    public long AllocatedSize { get; init; }

    /// <summary>
    /// Number of files below the folder.
    /// </summary>
    public long FileCount { get; init; }

    /// <summary>
    /// Number of folders below the folder, not counting skipped links.
    /// </summary>
    public long FolderCount { get; init; }

    /// <summary>
    /// The latest write time of any file below the folder, or null when it holds no files.
    /// </summary>
    public DateTimeOffset? LastWriteTime { get; init; }

    /// <summary>
    /// Kept child folders, largest first. Empty below <see cref="DiskMapOptions.MaxDepth"/>.
    /// </summary>
    public IReadOnlyList<DiskMapNode> Children { get; init; } = [];
    #endregion
}
