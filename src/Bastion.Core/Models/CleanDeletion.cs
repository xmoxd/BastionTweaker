using Bastion.Core.Enums;

namespace Bastion.Core.Models;

/// <summary>
/// What a clean run deleted for one plan item.
/// </summary>
public sealed class CleanDeletion
{
    #region Properties
    /// <summary>
    /// Path of the plan item.
    /// </summary>
    public required string Path { get; init; }

    public CleanItemKind Kind { get; init; }

    /// <summary>
    /// True when the item itself is gone; false when parts of it were skipped.
    /// </summary>
    public bool Removed { get; init; }

    public long FileCount { get; init; }

    public long FolderCount { get; init; }

    /// <summary>
    /// Junctions and symbolic links removed. Their targets are never touched.
    /// </summary>
    public long LinkCount { get; init; }

    /// <summary>
    /// Space on disk the deleted files held, in bytes.
    /// </summary>
    public long BytesFreed { get; init; }
    #endregion
}
