using System.Globalization;
using Bastion.Core.Constants;
using Bastion.Core.Enums;
using Bastion.Core.Interfaces;
using Bastion.Core.Models;
using Bastion.Core.Services;
using Bastion.Windows.Storage;

namespace Bastion.Windows.Cleaning;

/// <summary>
/// Builds clean plans from the safe storage findings. Planning only reads.
///
/// Flow: scan with the build output, NuGet, temporary files and (when asked for) component
/// store detectors, so the protected-folder policy applies exactly as in "scan storage";
/// keep the safe findings a clean may touch, then expand each into the items that would
/// be deleted:
/// - build output: the bin or obj folder itself, allowed inside its project folder;
/// - the NuGet HTTP cache: each entry at the top of the cache;
/// - a temporary folder (the current user's, Windows\Temp or another account's): each
///   top-level entry holding something neither created nor written in the last 24 hours,
///   counting only those files;
/// - the component store, only when the request asks for it: one item for Windows'
///   standard component cleanup, sized by DISM's estimate;
/// - Windows Update leftovers and Delivery Optimization files: one item each for Windows'
///   own Disk Cleanup handler, sized by measuring the folder it cleans;
/// - an error report or crash dump folder: each top-level entry, whatever its age;
/// - the thumbnail cache: each thumbcache_*.db file directly in its folder.
/// Every other finding is left out, and so is any item that is, lies inside or holds an
/// excluded path.
///
/// When the request asks for review candidates (the app's scan does, for Full and Custom
/// modes), the plan also offers:
/// - each version folder in the NuGet global packages folder. It is suggested, and so
///   cleaned in Full mode, only when no obj\project.assets.json under the build folders
///   refers to it and every file in it was created and written more than 90 days ago.
///   Last-access times are never read;
/// - each bin or obj folder without restore evidence, which git says holds nothing
///   tracked. It is never suggested: only a person can tick it, in Custom mode;
/// - emptying the Recycle Bin, and each browser cache folder whose browser was closed at
///   the scan. Neither is ever suggested: only a person can tick them, in Custom mode.
/// </summary>
public sealed class CleanPlanner : ICleanPlanner
{
    #region Constants
    private const int ListingBufferSize = 64 * 1024;
    private const string ObjFolderName = "obj";
    private const string AssetsFileName = "project.assets.json";
    private const string RecycleBinItemCountFact = "itemCount";
    #endregion

    #region Static Fields
    private static readonly StorageCategory[] cleanableCategories = [StorageCategory.BuildOutput, StorageCategory.NuGetCache, StorageCategory.TemporaryFiles, StorageCategory.WindowsTemporaryFiles, StorageCategory.OtherUsersTemporaryFiles, StorageCategory.ComponentStore, StorageCategory.WindowsUpdateLeftovers, StorageCategory.DeliveryOptimizationFiles, StorageCategory.ErrorReports, StorageCategory.ThumbnailCache, StorageCategory.RecycleBin, StorageCategory.BrowserCache];
    #endregion

    #region Fields
    private readonly StorageScanner scanner;
    private readonly StorageScanner scannerWithComponentStore;
    private readonly IStorageLocationsProvider locationsProvider;
    private readonly IDiskMap diskMap;
    private readonly TimeProvider timeProvider;
    private readonly IGitRepository gitRepository;
    #endregion

    public CleanPlanner(IEnumerable<IStorageDetector> detectors, IStorageLocationsProvider locationsProvider, IElevationService elevationService, IDiskMap diskMap, IGitRepository gitRepository, TimeProvider timeProvider)
    {
        this.gitRepository = gitRepository;
        List<IStorageDetector> cleanable = detectors.Where(detector => cleanableCategories.Contains(detector.Category)).ToList();
        scanner = new StorageScanner(cleanable.Where(detector => detector.Category != StorageCategory.ComponentStore), locationsProvider, elevationService);
        scannerWithComponentStore = new StorageScanner(cleanable, locationsProvider, elevationService);
        this.locationsProvider = locationsProvider;
        this.diskMap = diskMap;
        this.timeProvider = timeProvider;
    }

    #region Public Methods
    public async Task<CleanPlan> CreatePlanAsync(StorageScanRequest request, CancellationToken cancellationToken)
    {
        StorageScanner chosen = request.IncludeComponentStoreCleanup ? scannerWithComponentStore : scanner;
        StorageScanRequest scanRequest = new StorageScanRequest { BuildRoots = request.BuildRoots, Exclusions = request.Exclusions, IncludeComponentStoreCleanup = request.IncludeComponentStoreCleanup, MeasureComponentStore = request.IncludeComponentStoreCleanup, IncludeReviewCandidates = request.IncludeReviewCandidates };
        StorageScanReport report = await chosen.ScanAsync(scanRequest, null, cancellationToken);
        return await CreatePlanAsync(report, request, cancellationToken);
    }

    public async Task<CleanPlan> CreatePlanAsync(StorageScanReport report, StorageScanRequest request, CancellationToken cancellationToken)
    {
        DateTimeOffset now = timeProvider.GetUtcNow();
        StorageLocations locations = locationsProvider.GetLocations(request);
        HashSet<string> temporaryFolders = GetTemporaryFolders(locations);
        HashSet<string> errorReportFolders = new HashSet<string>(CleanRules.GetErrorReportFolders(locations).Concat(CleanRules.GetCrashDumpFolders(locations)), StringComparer.OrdinalIgnoreCase);
        List<CleanPlanItem> items = [];

        foreach (StorageFinding finding in report.Findings.Where(IsCleanable))
        {
            if (finding.Category == StorageCategory.BuildOutput)
            {
                CleanPlanItem? item = await CreateBuildOutputItemAsync(finding, cancellationToken);

                if (item != null)
                    items.Add(item);
            }
            else if (finding.Category == StorageCategory.NuGetCache && string.Equals(finding.ExplanationKey, StorageExplanationKeys.NuGetHttpCache, StringComparison.Ordinal))
            {
                items.AddRange(await ExpandAsync(finding, CleanItemKind.CacheEntry, null, cancellationToken));
            }
            else if (IsTemporaryFolder(finding, temporaryFolders))
            {
                items.AddRange(await ExpandAsync(finding, CleanItemKind.TemporaryEntry, now, cancellationToken));
            }
            else if (finding.Category == StorageCategory.ComponentStore && request.IncludeComponentStoreCleanup)
            {
                CleanPlanItem? item = CreateComponentStoreItem(finding, locations);

                if (item != null)
                    items.Add(item);
            }
            else if (CleanRules.GetWindowsCleanupHandler(finding.Category) != null)
            {
                CleanPlanItem? item = CreateWindowsCleanupItem(finding, locations);

                if (item != null)
                    items.Add(item);
            }
            else if (finding.Category == StorageCategory.ErrorReports && errorReportFolders.Contains(StoragePath.Normalize(finding.Path)))
            {
                items.AddRange(await ExpandAsync(finding, CleanItemKind.DisposableEntry, null, cancellationToken));
            }
            else if (finding.Category == StorageCategory.ThumbnailCache && string.Equals(StoragePath.Normalize(finding.Path), CleanRules.GetThumbnailCacheFolder(locations), StringComparison.OrdinalIgnoreCase))
            {
                items.AddRange(CreateThumbnailCacheItems(finding));
            }
        }

        if (request.IncludeReviewCandidates)
        {
            items.AddRange(await CreatePackageVersionItemsAsync(report, now, cancellationToken));
            items.AddRange(await CreateUnverifiedBuildOutputItemsAsync(report, cancellationToken));
            items.AddRange(CreateRecycleBinItems(report, locations));
            items.AddRange(await CreateBrowserCacheItemsAsync(report, locations, cancellationToken));
        }

        ExclusionList exclusions = new ExclusionList(request.Exclusions);
        List<CleanPlanItem> ordered = items.Where(item => !exclusions.Overlaps(item.Path)).OrderBy(item => item.Path, StringComparer.OrdinalIgnoreCase).ToList();

        return new CleanPlan
        {
            Id = Guid.NewGuid().ToString("N"),
            CreatedAt = now,
            BuildRoots = locations.BuildRoots,
            Exclusions = exclusions.Paths,
            Items = ordered,
            TotalSizeOnDisk = ordered.Sum(item => item.SizeOnDisk),
            TotalFileCount = ordered.Sum(item => item.FileCount)
        };
    }
    #endregion

    #region Private Methods
    private async Task<CleanPlanItem?> CreateBuildOutputItemAsync(StorageFinding finding, CancellationToken cancellationToken)
    {
        string? projectFolder = Path.GetDirectoryName(finding.Path);

        string? resolvedProjectFolder = projectFolder != null ? FinalPath.TryResolve(projectFolder) : null;

        if (projectFolder == null || resolvedProjectFolder == null)
            return null;

        DiskMapResult map = await diskMap.MapAsync(finding.Path, new DiskMapOptions { MaxDepth = 0 }, null, cancellationToken);

        return new CleanPlanItem
        {
            Kind = CleanItemKind.BuildOutputFolder,
            Category = finding.Category,
            Path = finding.Path,
            AllowedRoot = projectFolder,
            ResolvedAllowedRoot = resolvedProjectFolder,
            IsFolder = true,
            SizeOnDisk = map.Root.AllocatedSize,
            FileCount = map.Root.FileCount
        };
    }

    /// <summary>
    /// One item per version folder of every package in the global packages folder the scan
    /// found, suggested when unused and old.
    /// </summary>
    private async Task<List<CleanPlanItem>> CreatePackageVersionItemsAsync(StorageScanReport report, DateTimeOffset now, CancellationToken cancellationToken)
    {
        List<CleanPlanItem> items = [];
        List<StorageFinding> globalFolders = report.Findings.Where(finding => finding.Category == StorageCategory.NuGetCache && string.Equals(finding.ExplanationKey, StorageExplanationKeys.NuGetGlobalPackages, StringComparison.Ordinal)).ToList();

        if (globalFolders.Count == 0)
            return items;

        HashSet<string> used = ReadUsedPackages(report);

        foreach (StorageFinding globalFolder in globalFolders)
        {
            foreach (string packageFolder in ListPlainFolders(globalFolder.Path))
            {
                cancellationToken.ThrowIfCancellationRequested();
                string? resolvedPackageFolder = FinalPath.TryResolve(packageFolder);

                if (resolvedPackageFolder == null)
                    continue;

                DiskMapResult map = await diskMap.MapAsync(packageFolder, new DiskMapOptions { MaxDepth = 1, FileFilter = AcceptEveryFile }, null, cancellationToken);
                Dictionary<string, DateTimeOffset> newest = NewestChangeByTopLevelEntry(packageFolder, map.MatchedFiles);
                HashSet<string> plainVersions = new HashSet<string>(ListPlainFolders(packageFolder), StringComparer.OrdinalIgnoreCase);

                foreach (DiskMapNode version in map.Root.Children)
                {
                    string versionName = Path.GetFileName(version.Path);

                    // A link or other reparse point among the versions is left alone.
                    if (!plainVersions.Contains(version.Path))
                        continue;

                    DateTimeOffset? lastChanged = newest.TryGetValue(versionName, out DateTimeOffset time) ? time : null;
                    bool isUsed = used.Contains(ProjectAssetsReader.ToKey(Path.GetFileName(packageFolder), versionName));
                    bool isOld = lastChanged != null && CleanRules.IsUnusedLongEnough(lastChanged.Value, now);

                    items.Add(new CleanPlanItem
                    {
                        Kind = CleanItemKind.PackageVersion,
                        Category = StorageCategory.NuGetCache,
                        Path = version.Path,
                        AllowedRoot = packageFolder,
                        ResolvedAllowedRoot = resolvedPackageFolder,
                        IsFolder = true,
                        SizeOnDisk = version.AllocatedSize,
                        FileCount = version.FileCount,
                        IsSuggested = !isUsed && isOld,
                        IsUsed = isUsed,
                        LastChanged = lastChanged
                    });
                }
            }
        }

        return items;
    }

    /// <summary>
    /// One item per bin or obj folder the scan could not confirm as build output, as long as
    /// git says nothing in it is tracked. Never suggested.
    /// </summary>
    private async Task<List<CleanPlanItem>> CreateUnverifiedBuildOutputItemsAsync(StorageScanReport report, CancellationToken cancellationToken)
    {
        List<StorageFinding> unverified = report.Findings.Where(finding => finding.Category == StorageCategory.BuildOutput && string.Equals(finding.ExplanationKey, StorageExplanationKeys.BuildOutputUnverified, StringComparison.Ordinal)).ToList();
        List<CleanPlanItem> items = [];

        if (unverified.Count == 0)
            return items;

        IReadOnlyList<GitTrackingResult> tracking = await gitRepository.GetTrackingAsync(unverified.Select(finding => finding.Path).ToList(), cancellationToken);

        for (int index = 0; index < unverified.Count; index++)
        {
            if (!BuildOutputRules.IsUntracked(tracking[index].State))
                continue;

            CleanPlanItem? item = await CreateBuildOutputItemAsync(unverified[index], cancellationToken);

            if (item == null)
                continue;

            items.Add(new CleanPlanItem
            {
                Kind = CleanItemKind.UnverifiedBuildOutput,
                Category = item.Category,
                Path = item.Path,
                AllowedRoot = item.AllowedRoot,
                ResolvedAllowedRoot = item.ResolvedAllowedRoot,
                IsFolder = true,
                SizeOnDisk = item.SizeOnDisk,
                FileCount = item.FileCount,
                LastChanged = unverified[index].LastUsed
            });
        }

        return items;
    }

    /// <summary>
    /// One item per browser cache folder the scan found while its browser was closed, as
    /// long as it is still a cache folder of one of the account's browser profiles. Never
    /// suggested.
    /// </summary>
    private async Task<List<CleanPlanItem>> CreateBrowserCacheItemsAsync(StorageScanReport report, StorageLocations locations, CancellationToken cancellationToken)
    {
        List<CleanPlanItem> items = [];
        string? localAppData = CleanRules.GetCurrentUserLocalAppData(locations);

        if (localAppData == null)
            return items;

        foreach (StorageFinding finding in report.Findings.Where(finding => finding.Category == StorageCategory.BrowserCache && finding.Safety == StorageSafety.Review && finding.Action == StorageAction.Delete))
        {
            BrowserProfile? profile = BrowserCacheRules.FindProfile(finding.Path, localAppData);
            string? resolvedProfile = profile != null ? FinalPath.TryResolve(profile.Path) : null;

            if (profile == null || resolvedProfile == null)
                continue;

            DiskMapResult map = await diskMap.MapAsync(finding.Path, new DiskMapOptions { MaxDepth = 0 }, null, cancellationToken);

            items.Add(new CleanPlanItem
            {
                Kind = CleanItemKind.BrowserCacheFolder,
                Category = StorageCategory.BrowserCache,
                Path = StoragePath.Normalize(finding.Path),
                AllowedRoot = profile.Path,
                ResolvedAllowedRoot = resolvedProfile,
                IsFolder = true,
                SizeOnDisk = map.Root.AllocatedSize,
                FileCount = map.Root.FileCount
            });
        }

        return items;
    }

    /// <summary>
    /// Turns a folder into one item per top-level entry. When <paramref name="now"/> is
    /// given, only files old enough to delete are counted, and an entry with none is left
    /// out; a folder with no files at all counts by its own age.
    /// </summary>
    private async Task<List<CleanPlanItem>> ExpandAsync(StorageFinding finding, CleanItemKind kind, DateTimeOffset? now, CancellationToken cancellationToken)
    {
        string root = finding.Path;
        List<NativeDirectoryEntry> entries = [];

        string? resolvedRoot = FinalPath.TryResolve(root);

        if (resolvedRoot == null || NativeDirectoryReader.ReadEntries(root, entries, new byte[ListingBufferSize]) != 0)
            return [];

        DiskMapResult map = await diskMap.MapAsync(root, new DiskMapOptions { MaxDepth = 0, FileFilter = AcceptEveryFile }, null, cancellationToken);
        Dictionary<string, EntryTotals> totals = SumByTopLevelEntry(root, map.MatchedFiles, now);
        List<CleanPlanItem> items = [];

        foreach (NativeDirectoryEntry entry in entries)
        {
            bool isLink = entry.IsReparsePoint && DiskMapWalk.IsNameSurrogate(entry.ReparseTag);

            // Other reparse points, such as cloud placeholders, are not deleted.
            if (entry.IsReparsePoint && !isLink)
                continue;

            bool entryIsOld = now == null || CleanRules.IsOldEnough(ToTime(entry.CreationFileTime), ToTime(entry.LastWriteFileTime), now.Value);
            long sizeOnDisk;
            long fileCount;

            if (isLink)
            {
                if (!entryIsOld)
                    continue;

                sizeOnDisk = 0;
                fileCount = 0;
            }
            else if (entry.IsDirectory)
            {
                EntryTotals entryTotals = totals.GetValueOrDefault(entry.Name);

                if (entryTotals.EligibleCount == 0 && (entryTotals.TotalCount > 0 || !entryIsOld))
                    continue;

                sizeOnDisk = entryTotals.EligibleSize;
                fileCount = entryTotals.EligibleCount;
            }
            else
            {
                if (!entryIsOld)
                    continue;

                sizeOnDisk = entry.AllocatedSize;
                fileCount = 1;
            }

            items.Add(new CleanPlanItem
            {
                Kind = kind,
                Category = finding.Category,
                Path = Path.Join(root, entry.Name),
                AllowedRoot = root,
                ResolvedAllowedRoot = resolvedRoot,
                IsFolder = entry.IsDirectory,
                IsLink = isLink,
                SizeOnDisk = sizeOnDisk,
                FileCount = fileCount
            });
        }

        return items;
    }
    #endregion

    #region Static Methods
    private static bool IsCleanable(StorageFinding finding)
    {
        if (finding.Safety != StorageSafety.Safe)
            return false;

        if (finding.Category == StorageCategory.ComponentStore || CleanRules.GetWindowsCleanupHandler(finding.Category) != null)
            return finding.Action == StorageAction.Compact;

        return finding.Action == StorageAction.Delete;
    }

    /// <summary>
    /// Every temporary folder a clean may empty, keyed by its category: the current
    /// user's, Windows\Temp and the other accounts' folders. The executor works the same
    /// list out again before it deletes anything.
    /// </summary>
    private static HashSet<string> GetTemporaryFolders(StorageLocations locations)
    {
        HashSet<string> folders = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        string? currentUserTemp = CleanRules.GetCurrentUserTempFolder(locations);

        if (currentUserTemp != null)
            folders.Add(Key(StorageCategory.TemporaryFiles, currentUserTemp));

        folders.Add(Key(StorageCategory.WindowsTemporaryFiles, CleanRules.GetWindowsTempFolder(locations)));

        foreach (string folder in CleanRules.GetOtherUsersTempFolders(locations))
            folders.Add(Key(StorageCategory.OtherUsersTemporaryFiles, folder));

        return folders;
    }

    private static bool IsTemporaryFolder(StorageFinding finding, HashSet<string> temporaryFolders)
    {
        return temporaryFolders.Contains(Key(finding.Category, StoragePath.Normalize(finding.Path)));
    }

    private static string Key(StorageCategory category, string folder)
    {
        return $"{category}|{folder}";
    }

    /// <summary>
    /// The component store's cleanup as one item: the WinSxS folder inside the Windows
    /// folder, sized by DISM's estimate of what it may reclaim.
    /// </summary>
    private static CleanPlanItem? CreateComponentStoreItem(StorageFinding finding, StorageLocations locations)
    {
        string? resolvedWindows = FinalPath.TryResolve(locations.WindowsDirectory);

        if (resolvedWindows == null || finding.SizeOnDisk <= 0)
            return null;

        return new CleanPlanItem
        {
            Kind = CleanItemKind.ComponentStoreCleanup,
            Category = finding.Category,
            Path = finding.Path,
            AllowedRoot = locations.WindowsDirectory,
            ResolvedAllowedRoot = resolvedWindows,
            IsFolder = true,
            SizeOnDisk = finding.SizeOnDisk,
            FileCount = 0
        };
    }

    /// <summary>
    /// Windows' own cleanup handler for Windows Update leftovers or Delivery Optimization
    /// files as one item: the folder it cleans, inside its parent, sized by the scan. Bastion
    /// never deletes the folder; the handler cleans it.
    /// </summary>
    private static CleanPlanItem? CreateWindowsCleanupItem(StorageFinding finding, StorageLocations locations)
    {
        string? folder = CleanRules.GetWindowsCleanupFolder(finding.Category, locations);
        string? parent = folder != null ? Path.GetDirectoryName(folder) : null;
        string? resolvedParent = parent != null ? FinalPath.TryResolve(parent) : null;

        if (folder == null || parent == null || resolvedParent == null || finding.SizeOnDisk <= 0 || !string.Equals(StoragePath.Normalize(finding.Path), folder, StringComparison.OrdinalIgnoreCase))
            return null;

        return new CleanPlanItem
        {
            Kind = CleanItemKind.WindowsCleanupHandler,
            Category = finding.Category,
            Path = folder,
            AllowedRoot = parent,
            ResolvedAllowedRoot = resolvedParent,
            IsFolder = true,
            SizeOnDisk = finding.SizeOnDisk,
            FileCount = 0
        };
    }

    /// <summary>
    /// One item per thumbcache_*.db file directly in the thumbnail cache folder, leaving out
    /// links and every other file.
    /// </summary>
    private static List<CleanPlanItem> CreateThumbnailCacheItems(StorageFinding finding)
    {
        string root = StoragePath.Normalize(finding.Path);
        string? resolvedRoot = FinalPath.TryResolve(root);
        List<NativeDirectoryEntry> entries = [];

        if (resolvedRoot == null || NativeDirectoryReader.ReadEntries(root, entries, new byte[ListingBufferSize]) != 0)
            return [];

        return entries
            .Where(entry => !entry.IsDirectory && !entry.IsReparsePoint && CleanRules.IsThumbnailCacheFile(entry.Name))
            .Select(entry => new CleanPlanItem
            {
                Kind = CleanItemKind.DisposableEntry,
                Category = StorageCategory.ThumbnailCache,
                Path = Path.Join(root, entry.Name),
                AllowedRoot = root,
                ResolvedAllowedRoot = resolvedRoot,
                SizeOnDisk = entry.AllocatedSize,
                FileCount = 1
            })
            .ToList();
    }

    /// <summary>
    /// Emptying the Recycle Bin as one item, when the scan found something in it. It stands
    /// at the $Recycle.Bin folder of the system drive but is emptied through Windows. Never
    /// suggested.
    /// </summary>
    private static List<CleanPlanItem> CreateRecycleBinItems(StorageScanReport report, StorageLocations locations)
    {
        string path = CleanRules.GetRecycleBinPath(locations);
        StorageFinding? finding = report.Findings.FirstOrDefault(candidate => candidate.Category == StorageCategory.RecycleBin && candidate.Safety == StorageSafety.Review && candidate.Action == StorageAction.Delete && string.Equals(StoragePath.Normalize(candidate.Path), path, StringComparison.OrdinalIgnoreCase));
        string root = StoragePath.Normalize(locations.SystemDrive);
        string? resolvedRoot = FinalPath.TryResolve(root);

        if (finding == null || resolvedRoot == null)
            return [];

        long itemCount = long.TryParse(finding.Facts.GetValueOrDefault(RecycleBinItemCountFact), NumberStyles.None, CultureInfo.InvariantCulture, out long count) ? count : 0;

        return
        [
            new CleanPlanItem
            {
                Kind = CleanItemKind.RecycleBinContents,
                Category = StorageCategory.RecycleBin,
                Path = path,
                AllowedRoot = root,
                ResolvedAllowedRoot = resolvedRoot,
                IsFolder = true,
                SizeOnDisk = finding.SizeOnDisk,
                FileCount = itemCount
            }
        ];
    }

    /// <summary>
    /// Every package version any restored project under the build folders refers to, read
    /// from the project.assets.json in each obj folder the scan found.
    /// </summary>
    private static HashSet<string> ReadUsedPackages(StorageScanReport report)
    {
        HashSet<string> used = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        foreach (StorageFinding finding in report.Findings.Where(finding => finding.Category == StorageCategory.BuildOutput && string.Equals(Path.GetFileName(Path.TrimEndingDirectorySeparator(finding.Path)), ObjFolderName, StringComparison.OrdinalIgnoreCase)))
        {
            string assets = Path.Join(finding.Path, AssetsFileName);

            try
            {
                using FileStream stream = new FileStream(assets, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
                ProjectAssetsReader.AddPackages(stream, used);
            }
            catch (Exception exception) when (exception is IOException || exception is UnauthorizedAccessException)
            {
            }
        }

        return used;
    }

    /// <summary>
    /// The folders directly inside a folder, leaving out links and other reparse points.
    /// </summary>
    private static List<string> ListPlainFolders(string folder)
    {
        List<NativeDirectoryEntry> entries = [];

        if (NativeDirectoryReader.ReadEntries(folder, entries, new byte[ListingBufferSize]) != 0)
            return [];

        return entries.Where(entry => entry.IsDirectory && !entry.IsReparsePoint).Select(entry => Path.Join(folder, entry.Name)).ToList();
    }

    /// <summary>
    /// The newest creation or write time of the files below each top-level folder of the
    /// root, keyed by folder name.
    /// </summary>
    private static Dictionary<string, DateTimeOffset> NewestChangeByTopLevelEntry(string root, IReadOnlyList<DiskMapFile> files)
    {
        Dictionary<string, DateTimeOffset> newest = new Dictionary<string, DateTimeOffset>(StringComparer.OrdinalIgnoreCase);

        foreach (DiskMapFile file in files)
        {
            string relativePath = Path.GetRelativePath(root, file.Path);
            int separator = relativePath.IndexOf(Path.DirectorySeparatorChar, StringComparison.Ordinal);

            if (separator < 0)
                continue;

            string name = relativePath[..separator];
            DateTimeOffset changed = file.CreationTime > file.LastWriteTime ? file.CreationTime : file.LastWriteTime;

            if (!newest.TryGetValue(name, out DateTimeOffset current) || changed > current)
                newest[name] = changed;
        }

        return newest;
    }

    private static bool AcceptEveryFile(string fileName)
    {
        return true;
    }

    private static DateTimeOffset ToTime(long fileTime)
    {
        return DiskMapAccumulator.ToDateTimeOffset(fileTime) ?? DateTimeOffset.MinValue;
    }

    /// <summary>
    /// Adds up the files below each top-level folder of the root, keyed by folder name.
    /// </summary>
    private static Dictionary<string, EntryTotals> SumByTopLevelEntry(string root, IReadOnlyList<DiskMapFile> files, DateTimeOffset? now)
    {
        Dictionary<string, EntryTotals> totals = new Dictionary<string, EntryTotals>(StringComparer.OrdinalIgnoreCase);

        foreach (DiskMapFile file in files)
        {
            string relativePath = Path.GetRelativePath(root, file.Path);
            int separator = relativePath.IndexOf(Path.DirectorySeparatorChar, StringComparison.Ordinal);

            // Files directly in the root are items of their own.
            if (separator < 0)
                continue;

            string name = relativePath[..separator];
            bool eligible = now == null || CleanRules.IsOldEnough(file.CreationTime, file.LastWriteTime, now.Value);
            EntryTotals current = totals.GetValueOrDefault(name);
            totals[name] = new EntryTotals(current.TotalCount + 1, current.EligibleCount + (eligible ? 1 : 0), current.EligibleSize + (eligible ? file.AllocatedSize : 0));
        }

        return totals;
    }
    #endregion

    private readonly record struct EntryTotals(long TotalCount, long EligibleCount, long EligibleSize);
}
