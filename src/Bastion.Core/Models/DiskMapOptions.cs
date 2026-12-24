namespace Bastion.Core.Models;

/// <summary>
/// How a disk map walk is done and what it keeps.
/// </summary>
public sealed class DiskMapOptions
{
    #region Properties
    /// <summary>
    /// How many folder levels below the root are kept as nodes. Zero keeps only the root;
    /// deeper folders are always walked and counted in their nearest kept ancestor.
    /// </summary>
    public int MaxDepth { get; init; }

    /// <summary>
    /// How many folders are read at the same time.
    /// </summary>
    public int MaxParallelism { get; init; } = Environment.ProcessorCount;

    /// <summary>
    /// Folder names, matched without regard to case, that are neither walked nor counted.
    /// </summary>
    public IReadOnlyCollection<string> ExcludedFolderNames { get; init; } = [];

    /// <summary>
    /// Full folder paths, matched without regard to case, that are neither walked nor counted.
    /// </summary>
    public IReadOnlyCollection<string> ExcludedFolderPaths { get; init; } = [];

    /// <summary>
    /// When above zero, every file at least this many bytes long is returned in
    /// <see cref="DiskMapResult.MatchedFiles"/>, whatever its name.
    /// </summary>
    public long MatchFilesFromSize { get; init; }

    /// <summary>
    /// When set, every file whose name it accepts is returned in
    /// <see cref="DiskMapResult.MatchedFiles"/>.
    /// </summary>
    public Func<string, bool>? FileFilter { get; init; }

    /// <summary>
    /// How often progress is reported while the walk runs.
    /// </summary>
    public TimeSpan ProgressInterval { get; init; } = TimeSpan.FromMilliseconds(250);
    #endregion
}
