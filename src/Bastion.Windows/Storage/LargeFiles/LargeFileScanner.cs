using Bastion.Core.Interfaces;
using Bastion.Core.Models;
using Bastion.Core.Services;
using Bastion.Windows.UserFiles;

namespace Bastion.Windows.Storage.LargeFiles;

/// <summary>
/// Finds the biggest files and folders on the chosen drives with the existing disk map,
/// run with the signed-in person's own rights.
///
/// The walk never enters the forbidden folders (system, protected, installed programs').
/// Listed are files at least the minimum size, and folders at least that size that are
/// more than their big files: a folder whose size is mostly one or two big files is left
/// out in favour of those files, and a folder is left out when a folder inside it is
/// listed. A game's folder is listed whole, as the game, and nothing inside it on its own.
/// A folder that holds a forbidden folder is never listed itself, though what else it holds
/// may be.
/// </summary>
public sealed class LargeFileScanner : ILargeFileScanner
{
    #region Constants
    private const int TreeDepth = 8;
    private const int MaxItems = 200;
    private const double BigFileShare = 0.5;
    #endregion

    #region Fields
    private readonly IDiskMap diskMap;
    private readonly IDesktopUserRights userRights;
    private readonly ILargeFileBoundariesSource boundariesSource;
    private readonly TimeProvider timeProvider;
    #endregion

    public LargeFileScanner(IDiskMap diskMap, IDesktopUserRights userRights, ILargeFileBoundariesSource boundariesSource, TimeProvider timeProvider)
    {
        this.diskMap = diskMap;
        this.userRights = userRights;
        this.boundariesSource = boundariesSource;
        this.timeProvider = timeProvider;
    }

    #region Public Methods
    public async Task<LargeFileReport> ScanAsync(LargeFileRequest request, IProgress<DiskMapProgress>? progress, CancellationToken cancellationToken)
    {
        LargeFileBoundaries boundaries = boundariesSource.GetBoundaries();
        List<LargeFileItem> items = [];
        int unreadable = 0;

        foreach (string driveRoot in request.DriveRoots)
        {
            DiskMapOptions options = new DiskMapOptions
            {
                MaxDepth = TreeDepth,
                MatchFilesFromSize = request.MinimumSize,
                ExcludedFolderPaths = boundaries.ForbiddenPaths.Where(path => StoragePath.IsSameOrInside(path, driveRoot)).ToList()
            };

            DiskMapResult map = await userRights.RunAsync(() => diskMap.MapAsync(driveRoot, options, progress, cancellationToken));
            unreadable += map.UnreadableFolders.Count;
            items.AddRange(Collect(map, request.MinimumSize, boundaries));
        }

        return new LargeFileReport
        {
            Items = items.OrderByDescending(item => item.SizeOnDisk).ThenBy(item => item.Path, StringComparer.OrdinalIgnoreCase).Take(MaxItems).ToList(),
            DriveRoots = request.DriveRoots,
            MinimumSize = request.MinimumSize,
            ScannedAt = timeProvider.GetUtcNow(),
            UnreadableFolderCount = unreadable
        };
    }
    #endregion

    #region Static Methods
    private static List<LargeFileItem> Collect(DiskMapResult map, long minimumSize, LargeFileBoundaries boundaries)
    {
        List<DiskMapFile> bigFiles = map.MatchedFiles.Where(file => file.LogicalSize >= minimumSize && !boundaries.IsForbidden(file.Path)).ToList();
        List<LargeFileItem> folders = [];
        foreach (DiskMapNode child in map.Root.Children)
            Visit(child, minimumSize, boundaries, bigFiles, folders);

        HashSet<string> listedFolders = new HashSet<string>(folders.Select(folder => folder.Path), StringComparer.OrdinalIgnoreCase);
        List<LargeFileItem> items = folders;

        foreach (DiskMapFile file in bigFiles)
        {
            if (IsInsideAny(file.Path, listedFolders) || boundaries.FindGame(file.Path) != null)
                continue;

            items.Add(new LargeFileItem
            {
                Path = file.Path,
                SizeOnDisk = file.AllocatedSize,
                LogicalSize = file.LogicalSize,
                LastChanged = file.CreationTime > file.LastWriteTime ? file.CreationTime : file.LastWriteTime
            });
        }

        return items;
    }

    /// <summary>
    /// Lists the node or folders inside it. Returns true when the node or anything inside it
    /// was listed.
    /// </summary>
    private static bool Visit(DiskMapNode node, long minimumSize, LargeFileBoundaries boundaries, List<DiskMapFile> bigFiles, List<LargeFileItem> listed)
    {
        if (node.AllocatedSize < minimumSize && node.LogicalSize < minimumSize)
            return false;

        InstalledGame? game = boundaries.FindGameFolder(node.Path);

        if (game != null)
        {
            listed.Add(CreateFolderItem(node, game));
            return true;
        }

        if (boundaries.IsInsideForbidden(node.Path))
            return false;

        bool childListed = false;

        foreach (DiskMapNode child in node.Children)
        {
            if (Visit(child, minimumSize, boundaries, bigFiles, listed))
                childListed = true;
        }

        // A folder holding a forbidden folder or a game is never listed itself.
        if (childListed || boundaries.IsForbidden(node.Path) || boundaries.FindGame(node.Path) != null)
            return childListed;

        long bigFileSize = bigFiles.Where(file => StoragePath.IsSameOrInside(file.Path, node.Path)).Sum(file => file.LogicalSize);

        if (bigFileSize >= node.LogicalSize * BigFileShare)
            return false;

        listed.Add(CreateFolderItem(node, null));
        return true;
    }

    private static LargeFileItem CreateFolderItem(DiskMapNode node, InstalledGame? game)
    {
        return new LargeFileItem
        {
            Path = node.Path,
            IsFolder = true,
            SizeOnDisk = node.AllocatedSize,
            LogicalSize = node.LogicalSize,
            FileCount = node.FileCount,
            LastChanged = node.LastWriteTime,
            GameName = game?.Name,
            GameSource = game?.Source
        };
    }

    private static bool IsInsideAny(string path, HashSet<string> folders)
    {
        for (string? parent = Path.GetDirectoryName(path); parent != null; parent = Path.GetDirectoryName(parent))
        {
            if (folders.Contains(parent))
                return true;
        }

        return false;
    }
    #endregion
}
