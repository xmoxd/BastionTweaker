using System.ComponentModel;
using System.Globalization;
using System.Text;
using Bastion.Core.Enums;
using Bastion.Core.Interfaces;
using Bastion.Core.Models;
using Bastion.Core.Services;

namespace Bastion.Windows.Cleaning;

/// <summary>
/// Applies a clean plan without trusting it.
///
/// Flow: refuse a plan older than ten minutes; work out again, from this machine and
/// this account, which roots a clean may touch; for each item, confirm it sits directly
/// in such a root and that the root still resolves where it did when the plan was made;
/// then hand it to the <see cref="HandleDeleter"/>, which checks each entry once more
/// through its handle as it deletes it, against the protected folders and every
/// exclusion: the plan's, the ones given now and the kept list as it is now. A plan file edited by hand can therefore name
/// nothing beyond what a fresh plan could.
///
/// Review items are taken only when the caller allows them (the app's clean, after a person
/// chose them): a NuGet package version must sit two levels inside a global packages folder
/// the .NET tooling names now, and unconfirmed build output must be a bin or obj folder of
/// a project under the build roots that git says holds nothing tracked, asked again now.
///
/// The component store's cleanup, when the plan holds it, runs after every deletion. It
/// is Windows' standard cleanup through DISM, never reset-base, and once started it is
/// left to finish. Windows' own Update Cleanup and Delivery Optimization cleanup run just
/// before it; Bastion never deletes the folders they clean.
///
/// Error reports, crash dumps and thumbnail cache files are deleted only from the folders
/// worked out again now. The Recycle Bin is emptied through Windows, and a browser cache
/// folder is deleted only while its browser is closed, asked again now; both are review
/// items. A temporary file another program has open is handed to Windows to delete at the
/// next restart, when Bastion runs elevated, and reported as such rather than skipped.
/// </summary>
public sealed class CleanExecutor : ICleanExecutor
{
    #region Constants
    private const string HttpCacheName = "http-cache";
    private const string GlobalPackagesName = "global-packages";
    private const string ComponentStoreFolderName = "WinSxS";
    #endregion

    #region Static Fields
    private static readonly string[] buildOutputNames = ["bin", "obj"];
    private static readonly CompositeFormat tooOldFormat = CompositeFormat.Parse("The plan was made {0:0.0} minutes ago; a plan older than {1} minutes is refused. Make a new plan with \"clean storage --plan\".");
    #endregion

    #region Fields
    private readonly IStorageLocationsProvider locationsProvider;
    private readonly INuGetLocator nuGetLocator;
    private readonly TimeProvider timeProvider;
    private readonly ExclusionResolver exclusionResolver;
    private readonly IComponentStoreCleaner componentStoreCleaner;
    private readonly IGitRepository gitRepository;
    private readonly IWindowsCleanupRunner windowsCleanupRunner;
    private readonly IRecycleBin recycleBin;
    private readonly IRunningProcesses runningProcesses;
    private readonly IRestartDeleter restartDeleter;
    #endregion

    public CleanExecutor(IStorageLocationsProvider locationsProvider, INuGetLocator nuGetLocator, TimeProvider timeProvider, ExclusionResolver exclusionResolver, IComponentStoreCleaner componentStoreCleaner, IGitRepository gitRepository, IWindowsCleanupRunner windowsCleanupRunner, IRecycleBin recycleBin, IRunningProcesses runningProcesses, IRestartDeleter restartDeleter)
    {
        this.windowsCleanupRunner = windowsCleanupRunner;
        this.recycleBin = recycleBin;
        this.runningProcesses = runningProcesses;
        this.restartDeleter = restartDeleter;
        this.gitRepository = gitRepository;
        this.componentStoreCleaner = componentStoreCleaner;
        this.exclusionResolver = exclusionResolver;
        this.locationsProvider = locationsProvider;
        this.nuGetLocator = nuGetLocator;
        this.timeProvider = timeProvider;
    }

    #region Public Methods
    public async Task<CleanRun> ApplyAsync(CleanPlan plan, IReadOnlyList<string> exclusions, bool allowReviewItems, CancellationToken cancellationToken)
    {
        DateTimeOffset startedAt = timeProvider.GetUtcNow();

        if (!CleanRules.IsPlanFresh(plan, startedAt))
        {
            string message = string.Format(CultureInfo.InvariantCulture, tooOldFormat, (startedAt - plan.CreatedAt).TotalMinutes, CleanRules.PlanLifetime.TotalMinutes);
            return CreateRun(plan, CleanOutcome.Refused, startedAt, startedAt, [], [], message);
        }

        AllowedRoots roots = await GetAllowedRootsAsync(plan, cancellationToken);
        ExclusionList allExclusions = await exclusionResolver.ResolveAsync(plan.Exclusions.Concat(exclusions), cancellationToken);
        HandleDeleter deleter = new HandleDeleter(roots.ProtectedFolders, allExclusions, restartDeleter);
        List<CleanDeletion> deleted = [];
        List<CleanSkip> skipped = [];
        HashSet<string> untracked = await FindUntrackedAsync(plan.Items, allowReviewItems, cancellationToken);

        foreach (CleanPlanItem item in InDeletionOrder(plan.Items))
        {
            cancellationToken.ThrowIfCancellationRequested();

            if (CleanRules.IsReviewKind(item.Kind) && !allowReviewItems)
            {
                skipped.Add(new CleanSkip { Path = item.Path, Reason = CleanSkipReason.NotAllowed, Detail = "Review items are cleaned only from the app, after a person chose them." });
                continue;
            }

            if (item.Kind == CleanItemKind.UnverifiedBuildOutput && !untracked.Contains(item.Path))
            {
                skipped.Add(new CleanSkip { Path = item.Path, Reason = CleanSkipReason.NotAllowed, Detail = "Git could not confirm that nothing in the folder is tracked." });
                continue;
            }

            string? resolvedRoot = CheckItem(item, roots, skipped);

            if (resolvedRoot == null)
                continue;

            if (item.Kind == CleanItemKind.ComponentStoreCleanup)
            {
                await RunComponentStoreCleanupAsync(item, deleted, skipped, cancellationToken);
                continue;
            }

            if (item.Kind == CleanItemKind.WindowsCleanupHandler)
            {
                await RunWindowsCleanupAsync(item, deleted, skipped, cancellationToken);
                continue;
            }

            if (item.Kind == CleanItemKind.RecycleBinContents)
            {
                EmptyRecycleBin(item, deleted, skipped);
                continue;
            }

            if (item.Kind == CleanItemKind.BrowserCacheFolder && IsBrowserOpen(item, roots, skipped))
                continue;

            DeleteTarget target = new DeleteTarget
            {
                Path = item.Path,
                ResolvedRoot = resolvedRoot,
                AgeReference = item.Kind == CleanItemKind.TemporaryEntry ? startedAt : null,
                IsBuildOutput = item.Kind == CleanItemKind.BuildOutputFolder || item.Kind == CleanItemKind.UnverifiedBuildOutput,
                RequiresBuildEvidence = item.Kind != CleanItemKind.UnverifiedBuildOutput,
                RemoveAtRestartWhenInUse = item.Kind == CleanItemKind.TemporaryEntry
            };

            CleanDeletion deletion = deleter.Delete(target, item.Kind, skipped);

            if (deletion.FileCount + deletion.FolderCount + deletion.LinkCount > 0)
                deleted.Add(deletion);
        }

        return CreateRun(plan, CleanOutcome.Completed, startedAt, timeProvider.GetUtcNow(), deleted, skipped, null);
    }
    #endregion

    #region Private Methods
    /// <summary>
    /// Runs Windows' component cleanup for the plan's component store item. Nothing is
    /// started once the clean has been cancelled; once started, it runs to the end.
    /// </summary>
    private async Task RunComponentStoreCleanupAsync(CleanPlanItem item, List<CleanDeletion> deleted, List<CleanSkip> skipped, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();

        try
        {
            await componentStoreCleaner.CleanAsync(CancellationToken.None);
        }
        catch (Exception exception) when (exception is InvalidOperationException || exception is TimeoutException || exception is Win32Exception)
        {
            skipped.Add(new CleanSkip { Path = item.Path, Reason = CleanSkipReason.Failed, Detail = exception.Message });
            return;
        }

        // DISM does not say how much it freed; its estimate from the scan stands for it.
        deleted.Add(new CleanDeletion { Path = item.Path, Kind = item.Kind, Removed = false, BytesFreed = item.SizeOnDisk });
    }

    /// <summary>
    /// Runs Windows' own Disk Cleanup handler for the item's category. Nothing is started
    /// once the clean has been cancelled; once started, it runs to the end.
    /// </summary>
    private async Task RunWindowsCleanupAsync(CleanPlanItem item, List<CleanDeletion> deleted, List<CleanSkip> skipped, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        string? handler = CleanRules.GetWindowsCleanupHandler(item.Category);

        if (handler == null)
        {
            skipped.Add(new CleanSkip { Path = item.Path, Reason = CleanSkipReason.NotAllowed, Detail = "No Windows cleanup handles this item." });
            return;
        }

        try
        {
            await windowsCleanupRunner.RunAsync(handler, CancellationToken.None);
        }
        catch (Exception exception) when (exception is InvalidOperationException || exception is TimeoutException || exception is Win32Exception)
        {
            skipped.Add(new CleanSkip { Path = item.Path, Reason = CleanSkipReason.Failed, Detail = exception.Message });
            return;
        }

        // Windows does not say how much it freed; the scan's measurement stands for it.
        deleted.Add(new CleanDeletion { Path = item.Path, Kind = item.Kind, Removed = false, BytesFreed = item.SizeOnDisk });
    }

    private void EmptyRecycleBin(CleanPlanItem item, List<CleanDeletion> deleted, List<CleanSkip> skipped)
    {
        try
        {
            recycleBin.Empty();
        }
        catch (InvalidOperationException exception)
        {
            skipped.Add(new CleanSkip { Path = item.Path, Reason = CleanSkipReason.Failed, Detail = exception.Message });
            return;
        }

        deleted.Add(new CleanDeletion { Path = item.Path, Kind = item.Kind, Removed = true, FileCount = item.FileCount, BytesFreed = item.SizeOnDisk });
    }

    /// <summary>
    /// True, with the item skipped, when the browser that owns the cache folder is running
    /// now or the folder is no longer one of its cache folders.
    /// </summary>
    private bool IsBrowserOpen(CleanPlanItem item, AllowedRoots roots, List<CleanSkip> skipped)
    {
        BrowserProfile? profile = roots.LocalAppData != null ? BrowserCacheRules.FindProfile(item.Path, roots.LocalAppData) : null;

        if (profile == null)
        {
            skipped.Add(new CleanSkip { Path = item.Path, Reason = CleanSkipReason.NotAllowed, Detail = "Only cache folders of your browser profiles may be deleted." });
            return true;
        }

        if (!runningProcesses.IsRunning(profile.ProcessName))
            return false;

        skipped.Add(new CleanSkip { Path = item.Path, Reason = CleanSkipReason.InUse, Detail = $"Close {profile.BrowserName} to clean its cache." });
        return true;
    }

    /// <summary>
    /// The unconfirmed build output items git says hold nothing tracked, asked now.
    /// </summary>
    private async Task<HashSet<string>> FindUntrackedAsync(IReadOnlyList<CleanPlanItem> items, bool allowReviewItems, CancellationToken cancellationToken)
    {
        HashSet<string> untracked = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        List<string> folders = items.Where(item => item.Kind == CleanItemKind.UnverifiedBuildOutput).Select(item => item.Path).ToList();

        if (!allowReviewItems || folders.Count == 0)
            return untracked;

        IReadOnlyList<GitTrackingResult> tracking = await gitRepository.GetTrackingAsync(folders, cancellationToken);

        for (int index = 0; index < folders.Count; index++)
        {
            if (BuildOutputRules.IsUntracked(tracking[index].State))
                untracked.Add(folders[index]);
        }

        return untracked;
    }

    private async Task<AllowedRoots> GetAllowedRootsAsync(CleanPlan plan, CancellationToken cancellationToken)
    {
        StorageLocations locations = locationsProvider.GetLocations(new StorageScanRequest { BuildRoots = plan.BuildRoots });
        IReadOnlyList<NuGetCacheLocation> cacheLocations = await nuGetLocator.GetLocationsAsync(cancellationToken);
        List<string> httpCaches = cacheLocations.Where(location => string.Equals(location.Name, HttpCacheName, StringComparison.OrdinalIgnoreCase)).Select(location => StoragePath.Normalize(location.Path)).ToList();
        List<string> globalPackages = cacheLocations.Where(location => string.Equals(location.Name, GlobalPackagesName, StringComparison.OrdinalIgnoreCase)).Select(location => StoragePath.Normalize(location.Path)).ToList();

        Dictionary<StorageCategory, IReadOnlyList<string>> temporaryFolders = new Dictionary<StorageCategory, IReadOnlyList<string>>
        {
            [StorageCategory.WindowsTemporaryFiles] = [CleanRules.GetWindowsTempFolder(locations)],
            [StorageCategory.OtherUsersTemporaryFiles] = CleanRules.GetOtherUsersTempFolders(locations)
        };
        string? currentUserTemp = CleanRules.GetCurrentUserTempFolder(locations);

        if (currentUserTemp != null)
            temporaryFolders[StorageCategory.TemporaryFiles] = [currentUserTemp];

        string componentStore = StoragePath.Normalize(Path.Join(locations.WindowsDirectory, ComponentStoreFolderName));
        List<string> disposableFolders = [.. CleanRules.GetErrorReportFolders(locations), .. CleanRules.GetCrashDumpFolders(locations)];
        Dictionary<StorageCategory, string> windowsCleanupFolders = new Dictionary<StorageCategory, string>();

        foreach (StorageCategory category in Enum.GetValues<StorageCategory>())
        {
            string? folder = CleanRules.GetWindowsCleanupFolder(category, locations);

            if (folder != null)
                windowsCleanupFolders[category] = folder;
        }

        return new AllowedRoots(temporaryFolders, httpCaches, globalPackages, locations.BuildRoots, new ProtectedStoragePolicy(locations).Folders, StoragePath.Normalize(locations.WindowsDirectory), componentStore)
        {
            ErrorReportFolders = disposableFolders,
            ThumbnailCacheFolder = CleanRules.GetThumbnailCacheFolder(locations),
            WindowsCleanupFolders = windowsCleanupFolders,
            RecycleBin = CleanRules.GetRecycleBinPath(locations),
            LocalAppData = CleanRules.GetCurrentUserLocalAppData(locations)
        };
    }
    #endregion

    #region Static Methods
    /// <summary>
    /// The item's allowed root as it resolves now, or null, with the reason added to the
    /// skipped list, when the item may not be touched.
    /// </summary>
    private static string? CheckItem(CleanPlanItem item, AllowedRoots roots, List<CleanSkip> skipped)
    {
        string? refusal = CheckAllowed(item, roots);

        if (refusal != null)
        {
            skipped.Add(new CleanSkip { Path = item.Path, Reason = CleanSkipReason.NotAllowed, Detail = refusal });
            return null;
        }

        string? resolvedRoot = FinalPath.TryResolve(item.AllowedRoot);

        if (resolvedRoot == null)
        {
            skipped.Add(new CleanSkip { Path = item.Path, Reason = CleanSkipReason.Missing, Detail = $"The allowed root '{item.AllowedRoot}' no longer exists." });
            return null;
        }

        if (!string.Equals(resolvedRoot, item.ResolvedAllowedRoot, StringComparison.OrdinalIgnoreCase))
        {
            skipped.Add(new CleanSkip { Path = item.Path, Reason = CleanSkipReason.OutsideAllowedRoot, Detail = $"The allowed root now resolves to '{resolvedRoot}' instead of '{item.ResolvedAllowedRoot}'." });
            return null;
        }

        return resolvedRoot;
    }

    /// <summary>
    /// Returns why the item may not be deleted, or null when it may.
    /// </summary>
    private static string? CheckAllowed(CleanPlanItem item, AllowedRoots roots)
    {
        string root = StoragePath.Normalize(item.AllowedRoot);
        string path = StoragePath.Normalize(item.Path);

        if (!string.Equals(Path.GetDirectoryName(path), root, StringComparison.OrdinalIgnoreCase))
            return "The item is not directly inside its allowed root.";

        switch (item.Kind)
        {
            case CleanItemKind.TemporaryEntry:
                if (roots.TemporaryFolders.TryGetValue(item.Category, out IReadOnlyList<string>? folders) && folders.Contains(root, StringComparer.OrdinalIgnoreCase))
                    return null;

                return "Only entries of your temporary folder, Windows\\Temp or another account's temporary folder may be deleted.";

            case CleanItemKind.ComponentStoreCleanup:
                if (item.Category == StorageCategory.ComponentStore && string.Equals(root, roots.WindowsDirectory, StringComparison.OrdinalIgnoreCase) && string.Equals(path, roots.ComponentStore, StringComparison.OrdinalIgnoreCase))
                    return null;

                return "Component cleanup applies only to the Windows component store.";

            case CleanItemKind.WindowsCleanupHandler:
                if (roots.WindowsCleanupFolders.TryGetValue(item.Category, out string? cleanupFolder) && string.Equals(path, cleanupFolder, StringComparison.OrdinalIgnoreCase))
                    return null;

                return "Windows' own cleanup applies only to the Windows Update download folder and the Delivery Optimization cache.";

            case CleanItemKind.DisposableEntry:
                if (item.Category == StorageCategory.ErrorReports && roots.ErrorReportFolders.Contains(root, StringComparer.OrdinalIgnoreCase))
                    return null;

                if (item.Category == StorageCategory.ThumbnailCache && string.Equals(root, roots.ThumbnailCacheFolder, StringComparison.OrdinalIgnoreCase) && !item.IsFolder && CleanRules.IsThumbnailCacheFile(Path.GetFileName(path)))
                    return null;

                return "Only entries of the error report and crash dump folders, and thumbcache files of your thumbnail cache, may be deleted.";

            case CleanItemKind.RecycleBinContents:
                if (item.Category == StorageCategory.RecycleBin && string.Equals(path, roots.RecycleBin, StringComparison.OrdinalIgnoreCase))
                    return null;

                return "Only the Recycle Bin itself may be emptied.";

            case CleanItemKind.BrowserCacheFolder:
                if (item.Category == StorageCategory.BrowserCache && roots.LocalAppData != null && BrowserCacheRules.FindProfile(path, roots.LocalAppData) != null)
                    return null;

                return "Only cache folders of your browser profiles may be deleted.";

            case CleanItemKind.CacheEntry:
                if (item.Category == StorageCategory.NuGetCache && roots.HttpCaches.Contains(root, StringComparer.OrdinalIgnoreCase))
                    return null;

                return "Only entries of the NuGet HTTP cache may be deleted.";

            case CleanItemKind.PackageVersion:
                string? packagesFolder = Path.GetDirectoryName(root);

                if (item.Category == StorageCategory.NuGetCache && packagesFolder != null && roots.GlobalPackages.Contains(packagesFolder, StringComparer.OrdinalIgnoreCase))
                    return null;

                return "Only version folders of packages in the NuGet global packages folder may be deleted.";

            case CleanItemKind.BuildOutputFolder:
            case CleanItemKind.UnverifiedBuildOutput:
                bool isOutputFolder = buildOutputNames.Contains(Path.GetFileName(path), StringComparer.OrdinalIgnoreCase);
                bool isUnderBuildRoot = roots.BuildRoots.Any(buildRoot => StoragePath.IsSameOrInside(root, buildRoot));

                if (item.Category == StorageCategory.BuildOutput && isOutputFolder && isUnderBuildRoot)
                    return null;

                return "Only bin and obj folders of projects under the build roots may be deleted.";

            default:
                return "Unknown item kind.";
        }
    }

    /// <summary>
    /// Puts obj folders after every other deletion, so a bin folder is judged while the obj
    /// folder that proves it is still there, whatever order the plan file lists them in.
    /// Windows' own cleanup handlers come after them, and the component store's cleanup last
    /// of all.
    /// </summary>
    private static IEnumerable<CleanPlanItem> InDeletionOrder(IReadOnlyList<CleanPlanItem> items)
    {
        return items
            .OrderBy(item => item.Kind == CleanItemKind.ComponentStoreCleanup)
            .ThenBy(item => item.Kind == CleanItemKind.WindowsCleanupHandler)
            .ThenBy(item => (item.Kind == CleanItemKind.BuildOutputFolder || item.Kind == CleanItemKind.UnverifiedBuildOutput) && string.Equals(Path.GetFileName(Path.TrimEndingDirectorySeparator(item.Path)), "obj", StringComparison.OrdinalIgnoreCase));
    }

    private static CleanRun CreateRun(CleanPlan plan, CleanOutcome outcome, DateTimeOffset startedAt, DateTimeOffset finishedAt, List<CleanDeletion> deleted, List<CleanSkip> skipped, string? message)
    {
        return new CleanRun
        {
            Id = Guid.NewGuid().ToString("N"),
            Mode = CleanMode.Apply,
            Outcome = outcome,
            StartedAt = startedAt,
            FinishedAt = finishedAt,
            PlanId = plan.Id,
            Plan = plan,
            Deleted = deleted,
            Skipped = skipped,
            BytesFreed = deleted.Sum(deletion => deletion.BytesFreed),
            Message = message
        };
    }
    #endregion

    private sealed record AllowedRoots(IReadOnlyDictionary<StorageCategory, IReadOnlyList<string>> TemporaryFolders, IReadOnlyList<string> HttpCaches, IReadOnlyList<string> GlobalPackages, IReadOnlyList<string> BuildRoots, IReadOnlyList<ProtectedFolder> ProtectedFolders, string WindowsDirectory, string ComponentStore)
    {
        public IReadOnlyList<string> ErrorReportFolders { get; init; } = [];

        public string? ThumbnailCacheFolder { get; init; }

        public Dictionary<StorageCategory, string> WindowsCleanupFolders { get; init; } = [];

        public string RecycleBin { get; init; } = string.Empty;

        public string? LocalAppData { get; init; }
    }
}
