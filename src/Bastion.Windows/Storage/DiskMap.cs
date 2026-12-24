using Bastion.Core.Interfaces;
using Bastion.Core.Models;
using Bastion.Core.Services;

namespace Bastion.Windows.Storage;

/// <summary>
/// Walks folders with native directory listings, several folders at a time. It reports
/// logical and allocated sizes, never follows junctions or symbolic links (not even when
/// the root itself is one), records folders it cannot read, reports progress at intervals
/// and stops when cancelled. Hard-linked files are counted once per link.
/// </summary>
public sealed class DiskMap : IDiskMap
{
    #region Constants
    private const int ListingBufferSize = 64 * 1024;
    #endregion

    #region Public Methods
    public async Task<DiskMapResult> MapAsync(string rootPath, DiskMapOptions options, IProgress<DiskMapProgress>? progress, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        string root = StoragePath.Normalize(rootPath);

        if (!Directory.Exists(root))
            throw new DirectoryNotFoundException($"The folder '{root}' does not exist.");

        SkippedLink? rootLink = FindRootLink(root);

        if (rootLink != null)
            return new DiskMapResult { Root = new DiskMapNode { Path = root }, SkippedLinks = [rootLink] };

        DiskMapWalk walk = new DiskMapWalk(root, options, progress);
        return await walk.RunAsync(cancellationToken);
    }

    public DiskMapFile? GetFile(string filePath)
    {
        string path = StoragePath.Normalize(filePath);
        NativeDirectoryEntry? entry = FindEntry(path);

        if (entry == null || entry.Value.IsDirectory)
            return null;

        return DiskMapWalk.ToFile(path, entry.Value);
    }
    #endregion

    #region Private Methods
    private static SkippedLink? FindRootLink(string root)
    {
        if ((File.GetAttributes(root) & FileAttributes.ReparsePoint) == 0)
            return null;

        NativeDirectoryEntry? entry = FindEntry(root);

        if (entry == null || !DiskMapWalk.IsNameSurrogate(entry.Value.ReparseTag))
            return null;

        return new SkippedLink { Path = root, Kind = DiskMapWalk.ClassifyLink(entry.Value.ReparseTag), ReparseTag = entry.Value.ReparseTag };
    }

    private static NativeDirectoryEntry? FindEntry(string path)
    {
        string? folder = Path.GetDirectoryName(path);
        string name = Path.GetFileName(path);

        if (string.IsNullOrEmpty(folder) || string.IsNullOrEmpty(name))
            return null;

        List<NativeDirectoryEntry> entries = [];
        NativeDirectoryReader.ReadEntries(folder, entries, new byte[ListingBufferSize]);

        foreach (NativeDirectoryEntry entry in entries)
        {
            if (string.Equals(entry.Name, name, StringComparison.OrdinalIgnoreCase))
                return entry;
        }

        return null;
    }
    #endregion
}
