using System.Globalization;
using Bastion.Core.Constants;
using Bastion.Core.Enums;
using Bastion.Core.Models;
using Bastion.Core.Services;
using Bastion.Presentation.Constants;
using Bastion.Presentation.Enums;
using Bastion.Presentation.Models;
using Bastion.Presentation.ViewModels;
using CommunityToolkit.Mvvm.Input;

namespace Bastion.Presentation.Services;

/// <summary>
/// Turns a scan into the Clean page's groups, in the design's words.
///
/// Safe groups hold the safe items of the plan, one group per cleanable category, every row
/// ticked. The component store's cleanup is not a group: the page shows it as its own item,
/// off unless ticked. Review groups hold every review finding, plus safe findings the plan
/// does not cover (one the planner left out, such as an unreadable temporary folder). In
/// them, only the plan's review items can be ticked: NuGet package versions, ticked when the
/// planner suggests them, and build output without restore files, never ticked for the
/// person. Protected findings are not listed. Groups are ordered by size, largest first, and
/// so are rows.
///
/// Windows Update leftovers, Delivery Optimization files, error reports and crash dumps and
/// the thumbnail cache are safe groups (Figma: Redesign - Clean, more categories). The
/// Recycle Bin and browser caches are review groups, listed only when the scan found them;
/// their rows are never ticked for the person, and a cache whose browser is open says to
/// close it and cannot be ticked.
/// </summary>
public sealed class CleanResultsBuilder
{
    #region Constants
    private const string BuildOutputGlyph = "\uE943";
    private const string NuGetGlyph = "\uE7B8";
    private const string TemporaryGlyph = "\uE8A5";
    private const string VirtualMachineGlyph = "\uE7F4";
    private const string SystemFileGlyph = "\uE7E8";
    private const string AndroidGlyph = "\uE8EA";
    private const string DeveloperKitGlyph = "\uE90F";
    private const string GameGlyph = "\uE7FC";
    private const string OtherGlyph = "\uE8B7";
    private const string InUseGlyph = "\uE72E";
    private const string ChangedGlyph = "\uE70F";
    private const string AccessDeniedGlyph = "\uE8D7";
    private const string RecentGlyph = "\uE823";
    private const string SkippedGlyph = "\uE946";
    private const string RecycleBinGlyph = "\uE74D";
    private const string BrowserGlyph = "\uE774";
    private const string RestartGlyph = "\uE777";
    private const string BrowserFact = "browser";
    private const string HypervisorFact = "hypervisor";
    private const string HyperV = "Hyper-V";
    private const string VMware = "VMware";
    private const string MachineFact = "machine";
    private const string KindFact = "kind";
    private const string CheckpointKind = "checkpoint";
    private const string CheckpointNameFact = "checkpoint";
    private const string CheckpointCreatedFact = "checkpointCreated";
    private const string CheckpointDateFormat = "d MMMM yyyy";
    #endregion

    #region Static Fields
    private static readonly StorageCategory[] safeCategories = [StorageCategory.BuildOutput, StorageCategory.NuGetCache, StorageCategory.TemporaryFiles, StorageCategory.WindowsTemporaryFiles, StorageCategory.OtherUsersTemporaryFiles, StorageCategory.WindowsUpdateLeftovers, StorageCategory.DeliveryOptimizationFiles, StorageCategory.ErrorReports, StorageCategory.ThumbnailCache];

    private static readonly Dictionary<StorageCategory, string> categoryNames = new Dictionary<StorageCategory, string>
    {
        [StorageCategory.NuGetCache] = StringKeys.CleanCategoryNuGetCache,
        [StorageCategory.BuildOutput] = StringKeys.CleanCategoryBuildOutput,
        [StorageCategory.AndroidEmulator] = StringKeys.CleanCategoryAndroidEmulator,
        [StorageCategory.DeveloperKit] = StringKeys.CleanCategoryDeveloperKit,
        [StorageCategory.TemporaryFiles] = StringKeys.CleanCategoryTemporaryFiles,
        [StorageCategory.ComponentStore] = StringKeys.CleanCategoryComponentStore,
        [StorageCategory.SystemFile] = StringKeys.CleanCategorySystemFile,
        [StorageCategory.VirtualMachine] = StringKeys.CleanCategoryVirtualMachine,
        [StorageCategory.GameInstall] = StringKeys.CleanCategoryGameInstall,
        [StorageCategory.ProtectedFolder] = StringKeys.CleanCategoryProtectedFolder,
        [StorageCategory.WindowsTemporaryFiles] = StringKeys.CleanCategoryWindowsTemporaryFiles,
        [StorageCategory.OtherUsersTemporaryFiles] = StringKeys.CleanCategoryOtherUsersTemporaryFiles,
        [StorageCategory.WindowsUpdateLeftovers] = StringKeys.CleanCategoryWindowsUpdateLeftovers,
        [StorageCategory.DeliveryOptimizationFiles] = StringKeys.CleanCategoryDeliveryOptimizationFiles,
        [StorageCategory.ErrorReports] = StringKeys.CleanCategoryErrorReports,
        [StorageCategory.ThumbnailCache] = StringKeys.CleanCategoryThumbnailCache,
        [StorageCategory.RecycleBin] = StringKeys.CleanCategoryRecycleBin,
        [StorageCategory.BrowserCache] = StringKeys.CleanCategoryBrowserCache
    };

    private static readonly Dictionary<string, string> reviewReasons = new Dictionary<string, string>(StringComparer.Ordinal)
    {
        [StorageExplanationKeys.BuildOutput] = StringKeys.CleanReasonBuildOutputItem,
        [StorageExplanationKeys.BuildOutputUnverified] = StringKeys.CleanReasonBuildOutputUnverified,
        [StorageExplanationKeys.BuildOutputTracked] = StringKeys.CleanReasonBuildOutputTracked,
        [StorageExplanationKeys.BuildOutputUnchecked] = StringKeys.CleanReasonBuildOutputUnchecked,
        [StorageExplanationKeys.BuildOutputGitTimedOut] = StringKeys.CleanReasonBuildOutputGitTimedOut,
        [StorageExplanationKeys.NuGetGlobalPackages] = StringKeys.CleanReasonNuGetGlobalPackages,
        [StorageExplanationKeys.NuGetHttpCache] = StringKeys.CleanReasonCacheEntry,
        [StorageExplanationKeys.NuGetTemp] = StringKeys.CleanReasonNuGetTemp,
        [StorageExplanationKeys.NuGetPluginsCache] = StringKeys.CleanReasonNuGetPluginsCache,
        [StorageExplanationKeys.NuGetOther] = StringKeys.CleanReasonNuGetOther,
        [StorageExplanationKeys.AndroidDevice] = StringKeys.CleanReasonAndroidDevice,
        [StorageExplanationKeys.AndroidSystemImage] = StringKeys.CleanReasonAndroidSystemImage,
        [StorageExplanationKeys.DotNetSdk] = StringKeys.CleanReasonDotNetSdk,
        [StorageExplanationKeys.DotNetPack] = StringKeys.CleanReasonDotNetPack,
        [StorageExplanationKeys.WindowsKit] = StringKeys.CleanReasonWindowsKit,
        [StorageExplanationKeys.UserTemp] = StringKeys.CleanReasonUserTemp,
        [StorageExplanationKeys.WindowsTemp] = StringKeys.CleanReasonWindowsTemp,
        [StorageExplanationKeys.OtherUserTemp] = StringKeys.CleanReasonUserTemp,
        [StorageExplanationKeys.ComponentStore] = StringKeys.CleanReasonComponentStore,
        [StorageExplanationKeys.PageFile] = StringKeys.CleanReasonPageFile,
        [StorageExplanationKeys.HibernationFile] = StringKeys.CleanReasonHibernationFile,
        [StorageExplanationKeys.VirtualCheckpoint] = StringKeys.CleanReasonVirtualCheckpoint,
        [StorageExplanationKeys.GameInstall] = StringKeys.CleanReasonGameInstall,
        [StorageExplanationKeys.WindowsUpdateLeftovers] = StringKeys.CleanReasonWindowsCleanup,
        [StorageExplanationKeys.DeliveryOptimization] = StringKeys.CleanReasonWindowsCleanup,
        [StorageExplanationKeys.ErrorReports] = StringKeys.CleanReasonErrorReportEntry,
        [StorageExplanationKeys.CrashDumps] = StringKeys.CleanReasonErrorReportEntry,
        [StorageExplanationKeys.ThumbnailCache] = StringKeys.CleanReasonThumbnailCacheFile,
        [StorageExplanationKeys.RecycleBin] = StringKeys.CleanReasonRecycleBin
    };

    private static readonly Dictionary<CleanSkipReason, string> skipReasons = new Dictionary<CleanSkipReason, string>
    {
        [CleanSkipReason.NotAllowed] = StringKeys.CleanSkipNotAllowed,
        [CleanSkipReason.OutsideAllowedRoot] = StringKeys.CleanSkipOutsideAllowedRoot,
        [CleanSkipReason.Protected] = StringKeys.CleanSkipProtected,
        [CleanSkipReason.Excluded] = StringKeys.CleanSkipExcluded,
        [CleanSkipReason.Missing] = StringKeys.CleanSkipMissing,
        [CleanSkipReason.InUse] = StringKeys.CleanSkipInUse,
        [CleanSkipReason.AccessDenied] = StringKeys.CleanSkipAccessDenied,
        [CleanSkipReason.TooRecent] = StringKeys.CleanSkipTooRecent,
        [CleanSkipReason.NoProjectFile] = StringKeys.CleanSkipNoProjectFile,
        [CleanSkipReason.NoBuildEvidence] = StringKeys.CleanSkipNoBuildEvidence,
        [CleanSkipReason.SpecialFile] = StringKeys.CleanSkipSpecialFile,
        [CleanSkipReason.Changed] = StringKeys.CleanSkipChanged,
        [CleanSkipReason.Failed] = StringKeys.CleanSkipFailed,
        [CleanSkipReason.RemovedAtRestart] = StringKeys.CleanSkipRemovedAtRestart
    };

    private static readonly Dictionary<CleanSkipReason, string> skipPhrases = new Dictionary<CleanSkipReason, string>
    {
        [CleanSkipReason.NotAllowed] = StringKeys.CleanSkippedBecauseNotAllowed,
        [CleanSkipReason.OutsideAllowedRoot] = StringKeys.CleanSkippedBecauseOutsideAllowedRoot,
        [CleanSkipReason.Protected] = StringKeys.CleanSkippedBecauseProtected,
        [CleanSkipReason.Excluded] = StringKeys.CleanSkippedBecauseExcluded,
        [CleanSkipReason.Missing] = StringKeys.CleanSkippedBecauseMissing,
        [CleanSkipReason.InUse] = StringKeys.CleanSkippedBecauseInUse,
        [CleanSkipReason.AccessDenied] = StringKeys.CleanSkippedBecauseAccessDenied,
        [CleanSkipReason.TooRecent] = StringKeys.CleanSkippedBecauseTooRecent,
        [CleanSkipReason.NoProjectFile] = StringKeys.CleanSkippedBecauseNoProjectFile,
        [CleanSkipReason.NoBuildEvidence] = StringKeys.CleanSkippedBecauseNoBuildEvidence,
        [CleanSkipReason.SpecialFile] = StringKeys.CleanSkippedBecauseSpecialFile,
        [CleanSkipReason.Changed] = StringKeys.CleanSkippedBecauseChanged,
        [CleanSkipReason.Failed] = StringKeys.CleanSkippedBecauseFailed,
        [CleanSkipReason.RemovedAtRestart] = StringKeys.CleanSkippedBecauseRemovedAtRestart
    };
    #endregion

    #region Fields
    private readonly DisplayFormatter formatter;
    private readonly Action<string> openFolder;
    private readonly Action? openHyperVManager;
    #endregion

    public CleanResultsBuilder(DisplayFormatter formatter, Action<string> openFolder) : this(formatter, openFolder, null)
    {
    }

    /// <summary>
    /// With <paramref name="openHyperVManager"/>, the Virtual machines group offers to open
    /// Hyper-V Manager when it lists a Hyper-V machine.
    /// </summary>
    public CleanResultsBuilder(DisplayFormatter formatter, Action<string> openFolder, Action? openHyperVManager)
    {
        this.formatter = formatter;
        this.openFolder = openFolder;
        this.openHyperVManager = openHyperVManager;
    }

    #region Public Methods
    public string GetCategoryName(StorageCategory category)
    {
        return formatter.GetString(categoryNames[category]);
    }

    public IReadOnlyList<CategoryGroupViewModel> BuildSafeGroups(CleanPlan plan)
    {
        List<CategoryGroupViewModel> groups = [];

        foreach (StorageCategory category in safeCategories)
        {
            List<CleanPlanItem> items = plan.Items.Where(item => item.Category == category && !CleanRules.IsReviewKind(item.Kind)).ToList();

            if (items.Count == 0)
                continue;

            List<FindingRowViewModel> rows = items.Select(item => CreateRow(item).Tickable(item.Path, item.FileCount, true)).ToList();
            long fileCount = items.Sum(item => item.FileCount);
            groups.Add(category switch
            {
                StorageCategory.BuildOutput => CreateGroup(BuildOutputGlyph, StringKeys.CleanGroupBuildOutput, formatter.FormatPlural(rows.Count, StringKeys.CleanGroupBuildOutputCountOne, StringKeys.CleanGroupBuildOutputCount, DisplayFormatter.FormatNumber(rows.Count)), StringKeys.CleanShowAllFolders, rows),
                StorageCategory.NuGetCache => CreateGroup(NuGetGlyph, StringKeys.CleanGroupNuGetCache, formatter.FormatPlural(rows.Count, StringKeys.CleanGroupNuGetCacheCountOne, StringKeys.CleanGroupNuGetCacheCount, DisplayFormatter.FormatNumber(rows.Count)), StringKeys.CleanShowAllItems, rows),
                StorageCategory.WindowsTemporaryFiles => CreateGroup(TemporaryGlyph, StringKeys.CleanGroupWindowsTemp, formatter.FormatPlural(fileCount, StringKeys.CleanGroupWindowsTempCountOne, StringKeys.CleanGroupWindowsTempCount, DisplayFormatter.FormatNumber(fileCount)), StringKeys.CleanShowAllItems, rows),
                StorageCategory.OtherUsersTemporaryFiles => CreateGroup(TemporaryGlyph, StringKeys.CleanGroupOtherUsersTemp, formatter.FormatPlural(fileCount, StringKeys.CleanGroupOtherUsersTempCountOne, StringKeys.CleanGroupOtherUsersTempCount, DisplayFormatter.FormatNumber(fileCount)), StringKeys.CleanShowAllItems, rows),
                StorageCategory.WindowsUpdateLeftovers => CreateGroup(TemporaryGlyph, StringKeys.CleanGroupWindowsUpdate, formatter.GetString(StringKeys.CleanGroupWindowsUpdateCaption), StringKeys.CleanShowAllItems, rows),
                StorageCategory.DeliveryOptimizationFiles => CreateGroup(TemporaryGlyph, StringKeys.CleanGroupDeliveryOptimization, formatter.GetString(StringKeys.CleanGroupDeliveryOptimizationCaption), StringKeys.CleanShowAllItems, rows),
                StorageCategory.ErrorReports => CreateGroup(TemporaryGlyph, StringKeys.CleanGroupErrorReports, formatter.GetString(StringKeys.CleanGroupErrorReportsCaption), StringKeys.CleanShowAllItems, rows),
                StorageCategory.ThumbnailCache => CreateGroup(TemporaryGlyph, StringKeys.CleanGroupThumbnailCache, formatter.GetString(StringKeys.CleanGroupThumbnailCacheCaption), StringKeys.CleanShowAllItems, rows),
                _ => CreateGroup(TemporaryGlyph, StringKeys.CleanGroupTemporaryFiles, formatter.FormatPlural(rows.Count, StringKeys.CleanGroupTemporaryFilesCountOne, StringKeys.CleanGroupTemporaryFilesCount, DisplayFormatter.FormatNumber(rows.Count)), StringKeys.CleanShowAllItems, rows)
            });
        }

        return Order(groups);
    }

    public CleanReviewGroups BuildReviewGroups(CleanScanResult scan)
    {
        HashSet<string> covered = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        foreach (CleanPlanItem item in scan.Plan.Items)
        {
            covered.Add(Trim(item.Path));
            covered.Add(Trim(item.AllowedRoot));
        }

        List<CleanPlanItem> packages = scan.Plan.Items.Where(item => item.Kind == CleanItemKind.PackageVersion).ToList();
        Dictionary<string, CleanPlanItem> unverifiedItems = new Dictionary<string, CleanPlanItem>(StringComparer.OrdinalIgnoreCase);

        foreach (CleanPlanItem item in scan.Plan.Items.Where(item => item.Kind == CleanItemKind.UnverifiedBuildOutput))
            unverifiedItems.TryAdd(Trim(item.Path), item);

        List<StorageFinding> findings = scan.Report.Findings.Where(finding => IsForReview(finding, covered)).ToList();
        List<StorageFinding> virtualMachines = Take(findings, StorageCategory.VirtualMachine);
        List<StorageFinding> nuGet = Take(findings, StorageCategory.NuGetCache);
        List<StorageFinding> systemFiles = Take(findings, StorageCategory.SystemFile);
        List<StorageFinding> android = Take(findings, StorageCategory.AndroidEmulator);
        List<StorageFinding> kits = Take(findings, StorageCategory.DeveloperKit);
        List<StorageFinding> buildOutput = Take(findings, StorageCategory.BuildOutput);
        List<StorageFinding> games = Take(findings, StorageCategory.GameInstall);
        List<StorageFinding> recycleBin = Take(findings, StorageCategory.RecycleBin);
        List<StorageFinding> browserCaches = Take(findings, StorageCategory.BrowserCache);
        int devices = android.Count(finding => string.Equals(finding.ExplanationKey, StorageExplanationKeys.AndroidDevice, StringComparison.Ordinal));

        // The package versions stand for the global packages folder they were found in, so
        // that folder is not listed beside them.
        if (packages.Count > 0)
            nuGet.RemoveAll(finding => string.Equals(finding.ExplanationKey, StorageExplanationKeys.NuGetGlobalPackages, StringComparison.Ordinal));

        List<FindingRowViewModel> packageRows = nuGet.Select(CreateRow).Concat(packages.Select(CreatePackageRow)).ToList();
        List<FindingRowViewModel> buildOutputRows = buildOutput.Select(finding => CreateBuildOutputRow(finding, unverifiedItems)).ToList();
        CategoryGroupViewModel packageGroup = CreateReviewGroup(NuGetGlyph, StringKeys.CleanGroupNuGetPackages, formatter.GetString(StringKeys.CleanGroupNuGetPackagesCount), packageRows, StringKeys.CleanShowAllItems);
        CategoryGroupViewModel buildOutputGroup = CreateReviewGroup(BuildOutputGlyph, StringKeys.CleanGroupBuildOutput, FormatUnverifiedCount(buildOutput.Count), buildOutputRows, StringKeys.CleanShowAllFolders);

        List<CategoryGroupViewModel> groups =
        [
            CreateVirtualMachineGroup(virtualMachines),
            packageGroup,
            CreateReviewGroup(SystemFileGlyph, StringKeys.CleanGroupSystemFiles, formatter.FormatPlural(systemFiles.Count, StringKeys.CleanGroupSystemFilesCountOne, StringKeys.CleanGroupSystemFilesCount, DisplayFormatter.FormatNumber(systemFiles.Count)), systemFiles),
            CreateReviewGroup(AndroidGlyph, StringKeys.CleanGroupAndroid, formatter.Format(StringKeys.CleanGroupAndroidCount, formatter.FormatPlural(devices, StringKeys.CleanAndroidDevicesOne, StringKeys.CleanAndroidDevices, DisplayFormatter.FormatNumber(devices)), formatter.FormatPlural(android.Count - devices, StringKeys.CleanAndroidSystemImagesOne, StringKeys.CleanAndroidSystemImages, DisplayFormatter.FormatNumber(android.Count - devices))), android),
            CreateReviewGroup(DeveloperKitGlyph, StringKeys.CleanGroupDeveloperKits, formatter.FormatPlural(kits.Count, StringKeys.CleanGroupDeveloperKitsCountOne, StringKeys.CleanGroupDeveloperKitsCount, DisplayFormatter.FormatNumber(kits.Count)), kits),
            buildOutputGroup,
            CreateReviewGroup(GameGlyph, StringKeys.CleanGroupGames, formatter.FormatPlural(games.Count, StringKeys.CleanGroupGamesCountOne, StringKeys.CleanGroupGamesCount, DisplayFormatter.FormatNumber(games.Count)), games)
        ];

        Dictionary<string, CleanPlanItem> reviewItems = new Dictionary<string, CleanPlanItem>(StringComparer.OrdinalIgnoreCase);

        foreach (CleanPlanItem item in scan.Plan.Items.Where(item => item.Kind is CleanItemKind.RecycleBinContents or CleanItemKind.BrowserCacheFolder))
            reviewItems.TryAdd(Trim(item.Path), item);

        // The Recycle Bin and browser caches are listed only when the scan found them.
        if (recycleBin.Count > 0)
            groups.Add(CreateReviewGroup(RecycleBinGlyph, StringKeys.CleanGroupRecycleBin, formatter.GetString(StringKeys.CleanGroupRecycleBinCaption), recycleBin.Select(finding => CreateTickableRow(finding, reviewItems, GetReasonText(finding))).ToList(), StringKeys.CleanShowAllItems));

        if (browserCaches.Count > 0)
            groups.Add(CreateReviewGroup(BrowserGlyph, StringKeys.CleanGroupBrowserCaches, formatter.GetString(StringKeys.CleanGroupBrowserCachesCaption), browserCaches.Select(finding => CreateTickableRow(finding, reviewItems, GetBrowserReason(finding))).ToList(), StringKeys.CleanShowAllFolders));

        // What is left belongs to no designed group, such as a component store DISM could not
        // size. It is listed only when there is some.
        if (findings.Count > 0)
            groups.Add(CreateReviewGroup(OtherGlyph, StringKeys.CleanGroupOther, formatter.FormatPlural(findings.Count, StringKeys.CleanGroupOtherCountOne, StringKeys.CleanGroupOtherCount, DisplayFormatter.FormatNumber(findings.Count)), findings));

        return new CleanReviewGroups(Order(groups), packageRows.Count > 0 ? packageGroup : null, buildOutputRows.Count > 0 ? buildOutputGroup : null);
    }

    /// <summary>
    /// Sets the captions that follow the mode: what Full deletes from the package versions and
    /// the build output without restore files, or in Custom how much of them is ticked.
    /// </summary>
    public void ShowSelection(CleanReviewGroups review, CleanPlan plan, CleanSelectionMode mode, IReadOnlySet<string> ticked)
    {
        if (review.Packages != null)
        {
            List<CleanPlanItem> versions = plan.Items.Where(item => item.Kind == CleanItemKind.PackageVersion).ToList();
            List<CleanPlanItem> chosen = versions.Where(item => CleanSelector.IsSelected(item, mode, ticked)).ToList();
            string size = formatter.FormatTotalSize(chosen.Sum(item => item.SizeOnDisk));
            review.Packages.CountText = mode switch
            {
                CleanSelectionMode.Full when versions.Count > 0 => formatter.FormatPlural(chosen.Count, StringKeys.CleanPackagesFullOne, StringKeys.CleanPackagesFull, DisplayFormatter.FormatNumber(chosen.Count), size),
                CleanSelectionMode.Custom when versions.Count > 0 => formatter.Format(StringKeys.CleanPackagesCustom, DisplayFormatter.FormatNumber(chosen.Count), DisplayFormatter.FormatNumber(versions.Count), size),
                _ => formatter.GetString(StringKeys.CleanGroupNuGetPackagesCount)
            };
        }

        if (review.UnverifiedBuildOutput != null)
        {
            int count = review.UnverifiedBuildOutput.AllRows.Count;
            List<CleanPlanItem> chosen = plan.Items.Where(item => item.Kind == CleanItemKind.UnverifiedBuildOutput && CleanSelector.IsSelected(item, mode, ticked)).ToList();
            review.UnverifiedBuildOutput.CountText = mode switch
            {
                CleanSelectionMode.Full => formatter.FormatPlural(count, StringKeys.CleanUnverifiedFullOne, StringKeys.CleanUnverifiedFull, DisplayFormatter.FormatNumber(count)),
                CleanSelectionMode.Custom => formatter.FormatPlural(count, StringKeys.CleanUnverifiedCustomOne, StringKeys.CleanUnverifiedCustom, DisplayFormatter.FormatNumber(count), DisplayFormatter.FormatNumber(chosen.Count), formatter.FormatTotalSize(chosen.Sum(item => item.SizeOnDisk))),
                _ => FormatUnverifiedCount(count)
            };
        }
    }

    /// <summary>
    /// The confirmation's lines: one "Delete" line per group something is taken from, a "Run"
    /// line for the component store's cleanup, and a "Skip" line for a safe group unticked in
    /// Custom and for a component store that could be cleaned but is not ticked.
    /// </summary>
    public IReadOnlyList<ConfirmLine> BuildConfirmLines(CleanPlan plan, CleanPlan selected, CleanSelectionMode mode, ComponentStoreChoice componentStore)
    {
        List<ConfirmLine> lines = [];
        string delete = formatter.GetString(StringKeys.CleanConfirmDelete);
        string skip = formatter.GetString(StringKeys.CleanConfirmSkip);

        foreach (StorageCategory category in safeCategories)
        {
            List<CleanPlanItem> offered = plan.Items.Where(item => item.Category == category && !CleanRules.IsReviewKind(item.Kind)).ToList();
            List<CleanPlanItem> chosen = selected.Items.Where(item => item.Category == category && !CleanRules.IsReviewKind(item.Kind)).ToList();
            string name = formatter.GetString(GetSafeGroupKey(category));

            if (chosen.Count > 0 && chosen.All(item => item.Kind == CleanItemKind.WindowsCleanupHandler))
                lines.Add(new ConfirmLine(formatter.GetString(StringKeys.CleanConfirmRun), formatter.Format(StringKeys.CleanConfirmWindowsCleanup, name), formatter.FormatTotalSize(chosen.Sum(item => item.SizeOnDisk)), false));
            else if (chosen.Count > 0)
                lines.Add(new ConfirmLine(delete, formatter.Format(StringKeys.CleanConfirmLine, name, FormatCount(category, chosen)), formatter.FormatTotalSize(chosen.Sum(item => item.SizeOnDisk)), false));
            else if (offered.Count > 0 && mode == CleanSelectionMode.Custom)
                lines.Add(new ConfirmLine(skip, formatter.Format(StringKeys.CleanConfirmSkipUnticked, name), string.Empty, true));
        }

        List<CleanPlanItem> versions = selected.Items.Where(item => item.Kind == CleanItemKind.PackageVersion).ToList();

        if (versions.Count > 0)
        {
            string count = formatter.FormatPlural(versions.Count, StringKeys.CleanCountVersionsOne, StringKeys.CleanCountVersions, DisplayFormatter.FormatNumber(versions.Count));
            string key = mode == CleanSelectionMode.Full ? StringKeys.CleanConfirmPackagesUnused : StringKeys.CleanConfirmPackages;
            lines.Add(new ConfirmLine(delete, formatter.Format(key, count), formatter.FormatTotalSize(versions.Sum(item => item.SizeOnDisk)), false));
        }

        List<CleanPlanItem> unverified = selected.Items.Where(item => item.Kind == CleanItemKind.UnverifiedBuildOutput).ToList();

        if (unverified.Count > 0)
        {
            string count = formatter.FormatPlural(unverified.Count, StringKeys.CleanCountFoldersOne, StringKeys.CleanCountFolders, DisplayFormatter.FormatNumber(unverified.Count));
            lines.Add(new ConfirmLine(delete, formatter.Format(StringKeys.CleanConfirmUnverified, count), formatter.FormatTotalSize(unverified.Sum(item => item.SizeOnDisk)), false));
        }

        List<CleanPlanItem> recycleBin = selected.Items.Where(item => item.Kind == CleanItemKind.RecycleBinContents).ToList();

        if (recycleBin.Count > 0)
        {
            long count = recycleBin.Sum(item => item.FileCount);
            string items = formatter.FormatPlural(count, StringKeys.CleanCountItemsOne, StringKeys.CleanCountItems, DisplayFormatter.FormatNumber(count));
            lines.Add(new ConfirmLine(formatter.GetString(StringKeys.CleanConfirmEmpty), formatter.Format(StringKeys.CleanConfirmLine, formatter.GetString(StringKeys.CleanGroupRecycleBin), items), formatter.FormatTotalSize(recycleBin.Sum(item => item.SizeOnDisk)), false));
        }

        List<CleanPlanItem> browserCaches = selected.Items.Where(item => item.Kind == CleanItemKind.BrowserCacheFolder).ToList();

        if (browserCaches.Count > 0)
        {
            string count = formatter.FormatPlural(browserCaches.Count, StringKeys.CleanCountFoldersOne, StringKeys.CleanCountFolders, DisplayFormatter.FormatNumber(browserCaches.Count));
            lines.Add(new ConfirmLine(delete, formatter.Format(StringKeys.CleanConfirmLine, formatter.GetString(StringKeys.CleanGroupBrowserCaches), count), formatter.FormatTotalSize(browserCaches.Sum(item => item.SizeOnDisk)), false));
        }

        if (componentStore.IsSelected)
            lines.Add(new ConfirmLine(formatter.GetString(StringKeys.CleanConfirmRun), formatter.GetString(StringKeys.CleanConfirmComponentStoreLine), formatter.FormatTotalSize(componentStore.SizeOnDisk), false));
        else if (componentStore.CanSelect)
            lines.Add(new ConfirmLine(skip, formatter.Format(StringKeys.CleanConfirmSkipNotTicked, formatter.GetString(StringKeys.CleanComponentStoreName)), string.Empty, true));

        return lines;
    }

    /// <summary>
    /// The items a clean left alone, one collapsed group per reason, largest first. A group
    /// shows 50 rows when opened and 50 more after "Show more".
    /// </summary>
    public IReadOnlyList<CategoryGroupViewModel> BuildSkippedGroups(CleanRun run)
    {
        return GroupSkipped(run, true)
            .Select(group =>
            {
                List<FindingRowViewModel> rows = group.Items
                    .Select(skip => new FindingRowViewModel(GetName(skip.Item.Path, skip.Kind == SkippedItemKind.Folder), skip.Item.Path, formatter.GetString(skipReasons[group.Reason]), formatter.FormatItemSize(skip.Size), skip.Size, openFolder))
                    .OrderByDescending(row => row.SizeOnDisk)
                    .ThenBy(row => row.Path, StringComparer.OrdinalIgnoreCase)
                    .ToList();
                return CategoryGroupViewModel.CreatePaged(GetSkipGlyph(group.Reason), formatter.GetString(skipReasons[group.Reason]), FormatSkippedCount(group.Items.Count, group.Kind), formatter.FormatTotalSize(group.Size), group.Size, formatter.GetString(StringKeys.CleanShowMore), rows);
            })
            .ToList();
    }

    /// <summary>
    /// One sentence on what a clean left alone, such as "823 temporary files were in use and
    /// were left alone", or for several reasons "828 items were left alone: 823 temporary
    /// files were in use and 5 items had changed since the scan".
    /// </summary>
    public string BuildSkippedSentence(CleanRun run)
    {
        string sentence = BuildLeftAloneSentence(run);
        SkippedGroup? atRestart = GroupSkipped(run, true).FirstOrDefault(group => group.Reason == CleanSkipReason.RemovedAtRestart);

        if (atRestart == null)
            return sentence;

        return sentence + " " + formatter.Format(StringKeys.CleanFinishedRemovedAtRestart, FormatSkippedCount(atRestart.Items.Count, atRestart.Kind));
    }
    #endregion

    #region Private Methods
    /// <summary>
    /// The sentence on what a clean left alone, leaving out the files in use that Windows
    /// removes at the next restart.
    /// </summary>
    private string BuildLeftAloneSentence(CleanRun run)
    {
        List<SkippedGroup> groups = GroupSkipped(run, false);

        if (groups.Count == 0)
            return formatter.GetString(StringKeys.CleanFinishedNoneSkipped);

        if (groups.Count == 1)
        {
            SkippedGroup only = groups[0];
            return formatter.FormatPlural(only.Items.Count, StringKeys.CleanFinishedSkippedOneReasonOne, StringKeys.CleanFinishedSkippedOneReason, FormatSkippedCount(only.Items.Count, only.Kind), FormatPhrase(only));
        }

        List<string> parts = groups.Select(group => formatter.Format(StringKeys.CleanSkippedPart, FormatSkippedCount(group.Items.Count, group.Kind), FormatPhrase(group))).ToList();
        string list = string.Join(formatter.GetString(StringKeys.CleanListSeparator), parts.Take(parts.Count - 1)) + formatter.GetString(StringKeys.CleanListLastSeparator) + parts[^1];
        int total = groups.Sum(group => group.Items.Count);
        SkippedItemKind kind = groups.All(group => group.Kind == groups[0].Kind) ? groups[0].Kind : SkippedItemKind.Item;
        return formatter.Format(StringKeys.CleanFinishedSkippedReasons, FormatSkippedCount(total, kind), list);
    }
    private string FormatPhrase(SkippedGroup group)
    {
        string key = skipPhrases[group.Reason];
        return formatter.FormatPlural(group.Items.Count, key + DisplayFormatter.OneSuffix, key);
    }

    private string FormatSkippedCount(int count, SkippedItemKind kind)
    {
        string number = DisplayFormatter.FormatNumber(count);
        return kind switch
        {
            SkippedItemKind.TemporaryFile => formatter.FormatPlural(count, StringKeys.CleanSkippedCountTemporaryOne, StringKeys.CleanSkippedCountTemporary, number),
            SkippedItemKind.Folder => formatter.FormatPlural(count, StringKeys.CleanSkippedCountFoldersOne, StringKeys.CleanSkippedCountFolders, number),
            _ => formatter.FormatPlural(count, StringKeys.CleanSkippedCountItemsOne, StringKeys.CleanSkippedCountItems, number)
        };
    }

    private FindingRowViewModel CreateRow(CleanPlanItem item)
    {
        string reasonKey = item.Kind switch
        {
            CleanItemKind.BuildOutputFolder => StringKeys.CleanReasonBuildOutputItem,
            CleanItemKind.CacheEntry => StringKeys.CleanReasonCacheEntry,
            CleanItemKind.WindowsCleanupHandler => StringKeys.CleanReasonWindowsCleanup,
            CleanItemKind.DisposableEntry when item.Category == StorageCategory.ThumbnailCache => StringKeys.CleanReasonThumbnailCacheFile,
            CleanItemKind.DisposableEntry => StringKeys.CleanReasonErrorReportEntry,
            _ => StringKeys.CleanReasonTemporaryEntry
        };

        return new FindingRowViewModel(GetName(item.Path, item.Kind == CleanItemKind.BuildOutputFolder), item.Path, formatter.GetString(reasonKey), formatter.FormatItemSize(item.SizeOnDisk), item.SizeOnDisk, openFolder);
    }

    private FindingRowViewModel CreatePackageRow(CleanPlanItem item)
    {
        string reasonKey = item.IsSuggested ? StringKeys.CleanReasonPackageUnused : item.IsUsed ? StringKeys.CleanReasonPackageUsed : StringKeys.CleanReasonPackageRecent;
        FindingRowViewModel row = new FindingRowViewModel(GetName(item.Path, true), item.Path, formatter.GetString(reasonKey), formatter.FormatItemSize(item.SizeOnDisk), item.SizeOnDisk, openFolder);
        return row.Tickable(item.Path, item.FileCount, item.IsSuggested);
    }

    /// <summary>
    /// A folder without restore files can be ticked when the plan offers it; one git tracks
    /// or could not check keeps its reason and never can.
    /// </summary>
    private FindingRowViewModel CreateBuildOutputRow(StorageFinding finding, Dictionary<string, CleanPlanItem> unverifiedItems)
    {
        if (!unverifiedItems.TryGetValue(Trim(finding.Path), out CleanPlanItem? item))
            return CreateRow(finding);

        FindingRowViewModel row = new FindingRowViewModel(GetName(finding.Path, true), finding.Path, formatter.GetString(StringKeys.CleanReasonUnverifiedItem), formatter.FormatItemSize(item.SizeOnDisk), item.SizeOnDisk, openFolder);
        return row.Tickable(item.Path, item.FileCount, false);
    }

    /// <summary>
    /// A Recycle Bin or browser cache row, which can be ticked when the plan offers it and
    /// is never ticked for the person; otherwise it keeps its reason and cannot be.
    /// </summary>
    private FindingRowViewModel CreateTickableRow(StorageFinding finding, Dictionary<string, CleanPlanItem> reviewItems, string reason)
    {
        bool isBrowserCache = finding.Category == StorageCategory.BrowserCache;
        FindingRowViewModel row = new FindingRowViewModel(GetName(finding.Path, isBrowserCache), finding.Path, reason, formatter.FormatItemSize(finding.SizeOnDisk), finding.SizeOnDisk, openFolder);

        if (!reviewItems.TryGetValue(Trim(finding.Path), out CleanPlanItem? item))
            return row;

        return row.Tickable(item.Path, item.FileCount, false);
    }

    /// <summary>
    /// A browser cache row names its browser, and says to close it while it is open.
    /// </summary>
    private string GetBrowserReason(StorageFinding finding)
    {
        string browser = finding.Facts.GetValueOrDefault(BrowserFact) ?? string.Empty;
        string key = string.Equals(finding.ExplanationKey, StorageExplanationKeys.BrowserCacheBrowserOpen, StringComparison.Ordinal) ? StringKeys.CleanReasonBrowserOpen : StringKeys.CleanReasonBrowserCache;
        return formatter.Format(key, browser);
    }

    private string GetReasonText(StorageFinding finding)
    {
        return formatter.GetString(GetReasonKey(finding));
    }

    private string FormatUnverifiedCount(int count)
    {
        return formatter.FormatPlural(count, StringKeys.CleanGroupBuildOutputReviewCountOne, StringKeys.CleanGroupBuildOutputReviewCount, DisplayFormatter.FormatNumber(count));
    }

    /// <summary>
    /// Folders for build output, files for the temporary folders the design counts in files,
    /// items otherwise.
    /// </summary>
    private string FormatCount(StorageCategory category, List<CleanPlanItem> items)
    {
        if (category == StorageCategory.BuildOutput)
            return formatter.FormatPlural(items.Count, StringKeys.CleanCountFoldersOne, StringKeys.CleanCountFolders, DisplayFormatter.FormatNumber(items.Count));

        if (category is StorageCategory.WindowsTemporaryFiles or StorageCategory.OtherUsersTemporaryFiles)
        {
            long files = items.Sum(item => item.FileCount);
            return formatter.FormatPlural(files, StringKeys.CleanCountFilesOne, StringKeys.CleanCountFiles, DisplayFormatter.FormatNumber(files));
        }

        return formatter.FormatPlural(items.Count, StringKeys.CleanCountItemsOne, StringKeys.CleanCountItems, DisplayFormatter.FormatNumber(items.Count));
    }

    private FindingRowViewModel CreateRow(StorageFinding finding)
    {
        return new FindingRowViewModel(GetName(finding.Path, finding.Category == StorageCategory.BuildOutput), finding.Path, formatter.GetString(GetReasonKey(finding)), formatter.FormatItemSize(finding.SizeOnDisk), finding.SizeOnDisk, openFolder);
    }

    /// <summary>
    /// Virtual machines are listed by machine: its disk and checkpoint sizes, then each Hyper-V
    /// checkpoint with the date it was made. Nothing in it can be ticked; checkpoints are
    /// deleted in Hyper-V Manager, which merges them into the disk.
    /// </summary>
    private CategoryGroupViewModel CreateVirtualMachineGroup(List<StorageFinding> findings)
    {
        if (findings.Count == 0)
            return CreateReviewGroup(VirtualMachineGlyph, StringKeys.CleanGroupVirtualMachines, string.Empty, findings);

        List<VirtualMachineViewModel> machines = findings
            .GroupBy(finding => (Hypervisor: finding.Facts.GetValueOrDefault(HypervisorFact) ?? string.Empty, Machine: GetMachineName(finding)), MachineKeyComparer.Instance)
            .Select(machine => CreateMachine(machine.Key.Hypervisor, machine.Key.Machine, machine.ToList()))
            .OrderByDescending(machine => machine.SizeOnDisk)
            .ThenBy(machine => machine.Title, StringComparer.CurrentCultureIgnoreCase)
            .ToList();
        int checkpoints = machines.Sum(machine => machine.Checkpoints.Count);
        long size = findings.Sum(finding => finding.SizeOnDisk);
        string machineCount = formatter.FormatPlural(machines.Count, StringKeys.CleanVmMachinesOne, StringKeys.CleanVmMachines, DisplayFormatter.FormatNumber(machines.Count));
        string checkpointCount = formatter.FormatPlural(checkpoints, StringKeys.CleanVmCheckpointCountOne, StringKeys.CleanVmCheckpointCount, DisplayFormatter.FormatNumber(checkpoints));
        bool hasHyperV = findings.Any(finding => IsHyperV(finding));
        RelayCommand? open = hasHyperV && openHyperVManager != null ? new RelayCommand(openHyperVManager) : null;
        return new CategoryGroupViewModel(VirtualMachineGlyph, formatter.GetString(StringKeys.CleanGroupVirtualMachines), formatter.Format(StringKeys.CleanVmCount, machineCount, checkpointCount), formatter.FormatTotalSize(size), size, string.Empty, [])
        {
            Machines = machines,
            NoteText = formatter.GetString(StringKeys.CleanVmNote),
            NoteActionText = formatter.GetString(StringKeys.CleanVmOpenHyperVManager),
            NoteActionCommand = open
        };
    }

    private VirtualMachineViewModel CreateMachine(string hypervisor, string name, List<StorageFinding> files)
    {
        List<StorageFinding> checkpointFiles = files.Where(IsCheckpoint).ToList();
        long diskSize = files.Where(file => !IsCheckpoint(file)).Sum(file => file.SizeOnDisk);
        long checkpointSize = checkpointFiles.Sum(file => file.SizeOnDisk);
        string title = hypervisor.Length > 0 ? formatter.Format(StringKeys.CleanVmTitle, name, hypervisor) : name;
        string disk = formatter.FormatTotalSize(diskSize);
        List<CheckpointRow> rows = [];
        string summary;

        if (string.Equals(hypervisor, HyperV, StringComparison.OrdinalIgnoreCase))
        {
            rows = checkpointFiles.Select(CreateCheckpointRow).OrderByDescending(row => row.Created).ThenBy(row => row.Row.Name, StringComparer.CurrentCultureIgnoreCase).Select(row => row.Row).ToList();
            string checkpoints = rows.Count == 0 ? formatter.GetString(StringKeys.CleanVmNoCheckpoints) : formatter.FormatPlural(rows.Count, StringKeys.CleanVmCheckpointsOne, StringKeys.CleanVmCheckpoints, DisplayFormatter.FormatNumber(rows.Count), formatter.FormatTotalSize(checkpointSize));
            summary = formatter.Format(StringKeys.CleanVmSummary, disk, checkpoints);
        }
        else if (string.Equals(hypervisor, VMware, StringComparison.OrdinalIgnoreCase))
        {
            summary = formatter.Format(StringKeys.CleanVmSummaryVMware, formatter.FormatTotalSize(diskSize + checkpointSize));
        }
        else
        {
            summary = formatter.Format(StringKeys.CleanVmSummaryOther, formatter.FormatTotalSize(diskSize + checkpointSize));
        }

        return new VirtualMachineViewModel(title, summary, diskSize + checkpointSize, rows);
    }

    private (CheckpointRow Row, DateTimeOffset Created) CreateCheckpointRow(StorageFinding finding)
    {
        string name = finding.Facts.GetValueOrDefault(CheckpointNameFact) ?? Path.GetFileName(finding.Path);
        string size = formatter.FormatTotalSize(finding.SizeOnDisk);

        if (DateTimeOffset.TryParse(finding.Facts.GetValueOrDefault(CheckpointCreatedFact), CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind, out DateTimeOffset created))
            return (new CheckpointRow(name, formatter.Format(StringKeys.CleanVmCheckpointCreated, created.ToLocalTime().ToString(CheckpointDateFormat, CultureInfo.CurrentCulture)), size, finding.SizeOnDisk), created);

        return (new CheckpointRow(name, formatter.GetString(StringKeys.CleanVmCheckpointUnmatched), size, finding.SizeOnDisk), DateTimeOffset.MinValue);
    }

    private CategoryGroupViewModel CreateReviewGroup(string glyph, string nameKey, string countText, List<StorageFinding> findings)
    {
        string showAllKey = findings.Any(finding => finding.Category != StorageCategory.BuildOutput) ? StringKeys.CleanShowAllItems : StringKeys.CleanShowAllFolders;
        return CreateReviewGroup(glyph, nameKey, countText, findings.Select(CreateRow).ToList(), showAllKey);
    }

    private CategoryGroupViewModel CreateReviewGroup(string glyph, string nameKey, string countText, List<FindingRowViewModel> rows, string showAllKey)
    {
        string caption = rows.Count == 0 ? formatter.GetString(StringKeys.CleanNoneFound) : countText;
        return CreateGroup(glyph, nameKey, caption, showAllKey, rows);
    }

    private CategoryGroupViewModel CreateGroup(string glyph, string nameKey, string countText, string showAllKey, List<FindingRowViewModel> rows)
    {
        List<FindingRowViewModel> ordered = rows.OrderByDescending(row => row.SizeOnDisk).ThenBy(row => row.Path, StringComparer.OrdinalIgnoreCase).ToList();
        long size = ordered.Sum(row => row.SizeOnDisk);
        return new CategoryGroupViewModel(glyph, formatter.GetString(nameKey), countText, formatter.FormatTotalSize(size), size, formatter.Format(showAllKey, DisplayFormatter.FormatNumber(ordered.Count)), ordered);
    }
    #endregion

    #region Static Methods
    /// <summary>
    /// Groups the skipped items by reason, with the size the plan measured for each, largest
    /// group first.
    /// </summary>
    private static List<SkippedGroup> GroupSkipped(CleanRun run, bool includeRemovedAtRestart)
    {
        Dictionary<string, CleanPlanItem> planned = new Dictionary<string, CleanPlanItem>(StringComparer.OrdinalIgnoreCase);

        foreach (CleanPlanItem item in run.Plan?.Items ?? [])
            planned.TryAdd(Trim(item.Path), item);

        return run.Skipped
            .Where(skip => includeRemovedAtRestart || skip.Reason != CleanSkipReason.RemovedAtRestart)
            .Select(skip =>
            {
                CleanPlanItem? item = planned.GetValueOrDefault(Trim(skip.Path));
                return new SkippedEntry(skip, item?.SizeOnDisk ?? 0, KindOf(item));
            })
            .GroupBy(entry => entry.Item.Reason)
            .Select(group =>
            {
                List<SkippedEntry> items = group.ToList();
                SkippedItemKind kind = items.All(entry => entry.Kind == items[0].Kind) ? items[0].Kind : SkippedItemKind.Item;
                return new SkippedGroup(group.Key, items, items.Sum(entry => entry.Size), kind);
            })
            .OrderByDescending(group => group.Size)
            .ThenByDescending(group => group.Items.Count)
            .ToList();
    }

    private static string GetSafeGroupKey(StorageCategory category)
    {
        return category switch
        {
            StorageCategory.BuildOutput => StringKeys.CleanGroupBuildOutput,
            StorageCategory.NuGetCache => StringKeys.CleanGroupNuGetCache,
            StorageCategory.WindowsTemporaryFiles => StringKeys.CleanGroupWindowsTemp,
            StorageCategory.OtherUsersTemporaryFiles => StringKeys.CleanGroupOtherUsersTemp,
            StorageCategory.WindowsUpdateLeftovers => StringKeys.CleanGroupWindowsUpdate,
            StorageCategory.DeliveryOptimizationFiles => StringKeys.CleanGroupDeliveryOptimization,
            StorageCategory.ErrorReports => StringKeys.CleanGroupErrorReports,
            StorageCategory.ThumbnailCache => StringKeys.CleanGroupThumbnailCache,
            _ => StringKeys.CleanGroupTemporaryFiles
        };
    }

    private static SkippedItemKind KindOf(CleanPlanItem? item)
    {
        if (item == null)
            return SkippedItemKind.Item;

        if (item.Kind == CleanItemKind.BuildOutputFolder)
            return SkippedItemKind.Folder;

        return item.Category is StorageCategory.TemporaryFiles or StorageCategory.WindowsTemporaryFiles or StorageCategory.OtherUsersTemporaryFiles ? SkippedItemKind.TemporaryFile : SkippedItemKind.Item;
    }

    private static string GetSkipGlyph(CleanSkipReason reason)
    {
        return reason switch
        {
            CleanSkipReason.InUse => InUseGlyph,
            CleanSkipReason.Changed => ChangedGlyph,
            CleanSkipReason.AccessDenied => AccessDeniedGlyph,
            CleanSkipReason.TooRecent => RecentGlyph,
            CleanSkipReason.RemovedAtRestart => RestartGlyph,
            _ => SkippedGlyph
        };
    }

    private static List<CategoryGroupViewModel> Order(List<CategoryGroupViewModel> groups)
    {
        List<CategoryGroupViewModel> ordered = groups.OrderByDescending(group => group.SizeOnDisk).ToList();

        if (ordered.Count > 0 && ordered[0].AllRows.Count > 0)
            ordered[0].IsExpanded = true;

        return ordered;
    }

    private static bool IsForReview(StorageFinding finding, HashSet<string> covered)
    {
        if (finding.Category == StorageCategory.ProtectedFolder || finding.Safety == StorageSafety.Protected)
            return false;

        if (IsComponentStoreItem(finding))
            return false;

        return finding.Safety == StorageSafety.Review || !covered.Contains(Trim(finding.Path));
    }

    private static bool IsComponentStoreItem(StorageFinding finding)
    {
        return finding.Category == StorageCategory.ComponentStore && finding.Safety == StorageSafety.Safe && finding.Action == StorageAction.Compact && finding.SizeOnDisk > 0;
    }

    /// <summary>
    /// Removes the findings of one category from the list and returns them.
    /// </summary>
    private static List<StorageFinding> Take(List<StorageFinding> findings, StorageCategory category)
    {
        List<StorageFinding> taken = findings.Where(finding => finding.Category == category).ToList();
        findings.RemoveAll(finding => finding.Category == category);
        return taken;
    }

    /// <summary>
    /// The machine a disk or checkpoint belongs to, or, when nothing says, its file name for a
    /// disk and its folder's name for a checkpoint.
    /// </summary>
    private static string GetMachineName(StorageFinding finding)
    {
        string? machine = finding.Facts.GetValueOrDefault(MachineFact);

        if (!string.IsNullOrEmpty(machine))
            return machine;

        if (IsCheckpoint(finding))
            return Path.GetFileName(Path.GetDirectoryName(finding.Path) ?? finding.Path);

        return Path.GetFileNameWithoutExtension(finding.Path);
    }

    private static bool IsCheckpoint(StorageFinding finding)
    {
        return string.Equals(finding.Facts.GetValueOrDefault(KindFact), CheckpointKind, StringComparison.Ordinal) || string.Equals(finding.ExplanationKey, StorageExplanationKeys.VirtualCheckpoint, StringComparison.Ordinal);
    }

    private static bool IsHyperV(StorageFinding finding)
    {
        return string.Equals(finding.Facts.GetValueOrDefault(HypervisorFact), HyperV, StringComparison.OrdinalIgnoreCase);
    }

    private static string GetReasonKey(StorageFinding finding)
    {
        if (string.Equals(finding.ExplanationKey, StorageExplanationKeys.VirtualDisk, StringComparison.Ordinal))
        {
            string? hypervisor = finding.Facts.GetValueOrDefault(HypervisorFact);

            if (string.Equals(hypervisor, HyperV, StringComparison.OrdinalIgnoreCase))
                return StringKeys.CleanReasonVirtualDiskHyperV;

            if (string.Equals(hypervisor, VMware, StringComparison.OrdinalIgnoreCase))
                return StringKeys.CleanReasonVirtualDiskVMware;

            return StringKeys.CleanReasonVirtualDisk;
        }

        return reviewReasons.GetValueOrDefault(finding.ExplanationKey, StringKeys.CleanReasonOther);
    }

    /// <summary>
    /// A build folder is named with its project folder, such as App.Tests\bin; anything
    /// else by its own name.
    /// </summary>
    private static string GetName(string path, bool isBuildOutput)
    {
        string trimmed = Trim(path);
        string name = Path.GetFileName(trimmed);

        if (string.IsNullOrEmpty(name))
            return path;

        if (!isBuildOutput)
            return name;

        string? project = Path.GetFileName(Path.GetDirectoryName(trimmed));
        return string.IsNullOrEmpty(project) ? name : Path.Join(project, name);
    }

    private static string Trim(string path)
    {
        return path.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
    }
    #endregion

    private sealed record SkippedEntry(CleanSkip Item, long Size, SkippedItemKind Kind);

    private sealed record SkippedGroup(CleanSkipReason Reason, List<SkippedEntry> Items, long Size, SkippedItemKind Kind);

    /// <summary>
    /// Machines are told apart by hypervisor and name, ignoring case.
    /// </summary>
    private sealed class MachineKeyComparer : IEqualityComparer<(string Hypervisor, string Machine)>
    {
        public static readonly MachineKeyComparer Instance = new MachineKeyComparer();

        public bool Equals((string Hypervisor, string Machine) x, (string Hypervisor, string Machine) y)
        {
            return string.Equals(x.Hypervisor, y.Hypervisor, StringComparison.OrdinalIgnoreCase) && string.Equals(x.Machine, y.Machine, StringComparison.OrdinalIgnoreCase);
        }

        public int GetHashCode((string Hypervisor, string Machine) obj)
        {
            return HashCode.Combine(StringComparer.OrdinalIgnoreCase.GetHashCode(obj.Hypervisor), StringComparer.OrdinalIgnoreCase.GetHashCode(obj.Machine));
        }
    }
}
