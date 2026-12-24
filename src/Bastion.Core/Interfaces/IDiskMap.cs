using Bastion.Core.Models;

namespace Bastion.Core.Interfaces;

/// <summary>
/// Walks folders and measures them. A walk never follows junctions or symbolic links,
/// and a folder that cannot be read is recorded and skipped instead of failing the walk.
/// Sizes come in two forms: logical (file lengths) and allocated (space on disk).
/// </summary>
public interface IDiskMap
{
    /// <summary>
    /// Walks the folder and everything below it. Throws
    /// <see cref="DirectoryNotFoundException"/> when the folder does not exist and
    /// <see cref="OperationCanceledException"/> when cancelled.
    /// </summary>
    public Task<DiskMapResult> MapAsync(string rootPath, DiskMapOptions options, IProgress<DiskMapProgress>? progress, CancellationToken cancellationToken);

    /// <summary>
    /// Reads the sizes of one file from its folder's listing, which works even for files
    /// Windows keeps open, such as the page file. Returns null when the file is missing
    /// or its folder cannot be read.
    /// </summary>
    public DiskMapFile? GetFile(string filePath);
}
