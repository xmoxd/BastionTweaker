namespace Bastion.Core.Models;

/// <summary>
/// The outcome of a disk map walk.
/// </summary>
public sealed class DiskMapResult
{
    #region Properties
    /// <summary>
    /// The root folder with its totals and kept children.
    /// </summary>
    public required DiskMapNode Root { get; init; }

    /// <summary>
    /// Folders that could not be read. Their contents are missing from the totals.
    /// </summary>
    public IReadOnlyList<UnreadableFolder> UnreadableFolders { get; init; } = [];

    /// <summary>
    /// Junctions, symbolic links and other links that were not followed.
    /// </summary>
    public IReadOnlyList<SkippedLink> SkippedLinks { get; init; } = [];

    /// <summary>
    /// Files accepted by <see cref="DiskMapOptions.FileFilter"/>, in no particular order.
    /// </summary>
    public IReadOnlyList<DiskMapFile> MatchedFiles { get; init; } = [];

    /// <summary>
    /// How long the walk took.
    /// </summary>
    public TimeSpan Elapsed { get; init; }
    #endregion
}
