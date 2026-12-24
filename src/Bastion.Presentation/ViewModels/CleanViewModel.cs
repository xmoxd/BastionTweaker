using System.Collections.ObjectModel;
using Bastion.Core.Enums;
using Bastion.Core.Interfaces;
using Bastion.Core.Models;
using Bastion.Core.Services;
using Bastion.Presentation.Constants;
using Bastion.Presentation.Enums;
using Bastion.Presentation.Interfaces;
using Bastion.Presentation.Messages;
using Bastion.Presentation.Models;
using Bastion.Presentation.Services;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using CommunityToolkit.Mvvm.Messaging;

namespace Bastion.Presentation.ViewModels;

/// <summary>
/// The Clean page.
///
/// Flow: Scan runs in the background with progress and can be cancelled; the results show
/// what is safe to clean and what needs review. The mode decides what "Clean now" takes:
/// Quick the safe items, Full also the package versions the planner suggests, Custom exactly
/// the ticked rows, with a running total. "Clean now" lists exactly what will happen and
/// asks, then plans again and applies the selection in one step. A row the plan does not
/// offer, such as a virtual disk or a folder git tracks, can never be ticked. The finished screen shows freed space and the skipped
/// items grouped by reason, and tells the rest of the app a clean finished.
///
/// The component store is never measured by a scan. Its item shows the last measurement
/// and its date, and DISM runs only when the person presses Measure; Stop cancels it. It
/// can be ticked only when a measurement found something to reclaim.
/// </summary>
public sealed partial class CleanViewModel : ObservableObject
{
    #region Constants
    private const double FullProgress = 100;
    private const int StaleMeasurementDays = 30;
    #endregion

    #region Fields
    private readonly ICleaningEngine engine;
    private readonly ICleanJournal journal;
    private readonly IDialogService dialogs;
    private readonly IMessenger messenger;
    private readonly DisplayFormatter formatter;
    private readonly CleanResultsBuilder builder;
    private readonly TimeProvider timeProvider;
    private CleanScanResult? scan;
    private ComponentStoreMeasurement? componentStoreMeasurement;
    private long foundSafeSize;
    private long foundReviewSize;
    private CleanReviewGroups? review;
    private readonly Dictionary<StorageCategory, StorageStepProgress> scanSteps = [];
    #endregion

    #region Bindable Properties
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsReady), nameof(HasStarted), nameof(IsBusy), nameof(IsScanning), nameof(IsResults), nameof(IsFinished))]
    [NotifyCanExecuteChangedFor(nameof(CleanNowCommand), nameof(MeasureComponentStoreCommand))]
    public partial CleanPageState State { get; set; }

    [ObservableProperty]
    public partial string LastScanText { get; set; } = string.Empty;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasError))]
    public partial string ErrorText { get; set; } = string.Empty;

    [ObservableProperty]
    public partial string ProgressTitle { get; set; } = string.Empty;

    [ObservableProperty]
    public partial string ProgressDetail { get; set; } = string.Empty;

    [ObservableProperty]
    public partial double ProgressValue { get; set; }

    [ObservableProperty]
    public partial bool IsProgressIndeterminate { get; set; }

    [ObservableProperty]
    public partial string FoundSoFarText { get; set; } = string.Empty;

    [ObservableProperty]
    public partial string SafeSummaryText { get; set; } = string.Empty;

    [ObservableProperty]
    public partial bool HasSafeItems { get; set; }

    /// <summary>
    /// 0 for "Clean up", 1 for "Large files", as the selector beside the title shows them.
    /// </summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsCleanUpView), nameof(IsLargeFilesView))]
    public partial int ViewIndex { get; set; }

    /// <summary>
    /// 0 for Quick, 1 for Full and 2 for Custom, as the mode selector shows them.
    /// </summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(Mode), nameof(IsCustom), nameof(ModeDescription), nameof(ReviewDetailText))]
    public partial int ModeIndex { get; set; }

    /// <summary>
    /// What Clean now takes, such as "2,087 items, 46.8 GB" or in Custom "Selected: 3,124
    /// items, 66.3 GB".
    /// </summary>
    [ObservableProperty]
    public partial string SelectionText { get; set; } = string.Empty;

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(CleanNowCommand))]
    public partial bool HasSelection { get; set; }

    [ObservableProperty]
    public partial bool IsResultSuccess { get; set; }

    [ObservableProperty]
    public partial string ResultTitle { get; set; } = string.Empty;

    [ObservableProperty]
    public partial string ResultSummary { get; set; } = string.Empty;

    [ObservableProperty]
    public partial string ResultDetail { get; set; } = string.Empty;

    [ObservableProperty]
    public partial bool HasSkippedItems { get; set; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsComponentStoreNotMeasured), nameof(IsMeasuringComponentStore), nameof(IsComponentStoreMeasured))]
    [NotifyCanExecuteChangedFor(nameof(CleanNowCommand), nameof(MeasureComponentStoreCommand))]
    public partial ComponentStoreState ComponentStoreState { get; set; }

    /// <summary>
    /// True when the last measurement found space component cleanup could reclaim, so the
    /// component store can be ticked.
    /// </summary>
    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(CleanNowCommand))]
    public partial bool CanSelectComponentStore { get; set; }

    [ObservableProperty]
    public partial string ComponentStoreSizeText { get; set; } = string.Empty;

    /// <summary>
    /// "Not measured yet", the time measuring takes, or the date of the last measurement.
    /// </summary>
    [ObservableProperty]
    public partial string ComponentStoreStatusText { get; set; } = string.Empty;

    /// <summary>
    /// Whether Clean now also runs the component store's cleanup. Off after every scan.
    /// </summary>
    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(CleanNowCommand))]
    public partial bool IsComponentStoreSelected { get; set; }
    #endregion

    #region Properties
    public bool IsReady
    {
        get
        {
            return State == CleanPageState.Ready;
        }
    }

    /// <summary>
    /// Every step after the first, which scroll under the page title.
    /// </summary>
    public bool HasStarted
    {
        get
        {
            return State != CleanPageState.Ready;
        }
    }

    /// <summary>
    /// The progress card shows while scanning and while cleaning.
    /// </summary>
    public bool IsBusy
    {
        get
        {
            return State == CleanPageState.Scanning || State == CleanPageState.Cleaning;
        }
    }

    public bool IsScanning
    {
        get
        {
            return State == CleanPageState.Scanning;
        }
    }

    public bool IsResults
    {
        get
        {
            return State == CleanPageState.Results;
        }
    }

    public bool IsFinished
    {
        get
        {
            return State == CleanPageState.Finished;
        }
    }

    public bool IsComponentStoreNotMeasured
    {
        get
        {
            return ComponentStoreState == ComponentStoreState.NotMeasured;
        }
    }

    public bool IsMeasuringComponentStore
    {
        get
        {
            return ComponentStoreState == ComponentStoreState.Measuring;
        }
    }

    public bool IsComponentStoreMeasured
    {
        get
        {
            return ComponentStoreState == ComponentStoreState.Measured;
        }
    }

    public bool IsCleanUpView
    {
        get
        {
            return ViewIndex == 0;
        }
    }

    public bool IsLargeFilesView
    {
        get
        {
            return ViewIndex == 1;
        }
    }

    public CleanSelectionMode Mode
    {
        get
        {
            return ModeIndex switch
            {
                1 => CleanSelectionMode.Full,
                2 => CleanSelectionMode.Custom,
                _ => CleanSelectionMode.Quick
            };
        }
    }

    public bool IsCustom
    {
        get
        {
            return Mode == CleanSelectionMode.Custom;
        }
    }

    public string ModeDescription
    {
        get
        {
            return formatter.GetString(Mode switch
            {
                CleanSelectionMode.Full => StringKeys.CleanModeFullDescription,
                CleanSelectionMode.Custom => StringKeys.CleanModeCustomDescription,
                _ => StringKeys.CleanModeQuickDescription
            });
        }
    }

    public string ReviewDetailText
    {
        get
        {
            return formatter.GetString(Mode switch
            {
                CleanSelectionMode.Full => StringKeys.CleanReviewDetailFull,
                CleanSelectionMode.Custom => StringKeys.CleanReviewDetailCustom,
                _ => StringKeys.CleanReviewDetailQuick
            });
        }
    }

    public bool HasError
    {
        get
        {
            return ErrorText.Length > 0;
        }
    }

    public ObservableCollection<CategoryGroupViewModel> SafeGroups { get; } = [];

    public ObservableCollection<CategoryGroupViewModel> ReviewGroups { get; } = [];

    public ObservableCollection<CategoryGroupViewModel> SkippedGroups { get; } = [];
    #endregion

    public CleanViewModel(ICleaningEngine engine, ICleanJournal journal, IDialogService dialogs, IShellLauncher shell, ILocalizedStrings strings, IMessenger messenger, TimeProvider timeProvider)
    {
        this.engine = engine;
        this.journal = journal;
        this.dialogs = dialogs;
        this.messenger = messenger;
        this.timeProvider = timeProvider;
        formatter = new DisplayFormatter(strings);
        builder = new CleanResultsBuilder(formatter, shell.ShowInFolder, shell.CanOpenHyperVManager() ? shell.OpenHyperVManager : null);
        RefreshLastScan();
    }

    #region Public Methods
    /// <summary>
    /// Starts a scan when the page is opened with "Scan now", unless one is running or a
    /// clean is in progress.
    /// </summary>
    public void StartScanFromNavigation()
    {
        if (State == CleanPageState.Cleaning || !ScanCommand.CanExecute(null))
            return;

        ScanCommand.Execute(null);
    }
    #endregion

    #region Private Methods
    [RelayCommand(IncludeCancelCommand = true)]
    private async Task ScanAsync(CancellationToken cancellationToken)
    {
        CleanPageState stateIfCancelled = scan != null ? CleanPageState.Results : CleanPageState.Ready;
        ErrorText = string.Empty;
        foundSafeSize = 0;
        foundReviewSize = 0;
        scanSteps.Clear();
        ProgressTitle = formatter.GetString(StringKeys.CleanScanningTitle);
        ProgressDetail = formatter.GetString(StringKeys.CleanScanStarting);
        ProgressValue = 0;
        IsProgressIndeterminate = false;
        UpdateFoundSoFar();
        State = CleanPageState.Scanning;

        try
        {
            CleanScanResult result = await engine.ScanAsync(new Progress<StorageScanProgress>(OnScanProgress), cancellationToken);
            ShowResults(result);
        }
        catch (OperationCanceledException)
        {
            State = stateIfCancelled;
        }
        catch (Exception exception) when (exception is IOException || exception is UnauthorizedAccessException || exception is InvalidDataException || exception is InvalidOperationException)
        {
            scan = null;
            ErrorText = formatter.Format(StringKeys.CleanScanFailed, exception.Message);
            State = CleanPageState.Ready;
        }

        RefreshLastScan();
    }

    [RelayCommand(CanExecute = nameof(CanCleanNow))]
    private async Task CleanNowAsync()
    {
        if (scan == null)
            return;

        CleanScanResult current = scan;
        CleanSelection selection = CreateSelection();
        CleanPlan selected = CleanSelector.Select(current.Plan, selection);
        ComponentStoreMeasurement? componentStore = IsComponentStoreSelected && CanSelectComponentStore ? componentStoreMeasurement : null;
        bool includeComponentStore = componentStore != null;
        int count = selected.Items.Count + (includeComponentStore ? 1 : 0);
        long total = selected.TotalSizeOnDisk + (componentStore?.Finding.SizeOnDisk ?? 0);
        string title = formatter.FormatPlural(count, StringKeys.CleanConfirmTitleOne, StringKeys.CleanConfirmTitle, DisplayFormatter.FormatNumber(count));
        IReadOnlyList<ConfirmLine> lines = builder.BuildConfirmLines(current.Plan, selected, selection.Mode, CreateComponentStoreChoice());
        string footer = formatter.Format(StringKeys.CleanConfirmFooter, formatter.FormatTotalSize(total));
        bool confirmed = await dialogs.ConfirmListAsync(title, formatter.GetString(StringKeys.CleanConfirmIntro), lines, footer, formatter.GetString(StringKeys.CleanConfirmPrimary), formatter.GetString(StringKeys.CleanConfirmCancel));

        if (!confirmed)
            return;

        ProgressTitle = formatter.FormatPlural(count, StringKeys.CleanCleaningTitleOne, StringKeys.CleanCleaningTitle, DisplayFormatter.FormatNumber(count));
        ProgressDetail = formatter.GetString(includeComponentStore ? StringKeys.CleanCleaningDetailComponentStore : StringKeys.CleanCleaningDetail);
        IsProgressIndeterminate = true;
        State = CleanPageState.Cleaning;

        try
        {
            CleanRun run = await engine.CleanAsync(current, componentStore, selection, CancellationToken.None);
            ShowFinished(run);
            messenger.Send(new CleanFinishedMessage(run));
        }
        catch (Exception exception) when (exception is IOException || exception is UnauthorizedAccessException || exception is InvalidDataException || exception is InvalidOperationException)
        {
            ShowStopped(exception.Message);
        }

        scan = null;
        review = null;
        HasSafeItems = false;
        HasSelection = false;
        IsComponentStoreSelected = false;
    }

    private bool CanCleanNow()
    {
        if (State != CleanPageState.Results || ComponentStoreState == ComponentStoreState.Measuring)
            return false;

        return HasSelection || (CanSelectComponentStore && IsComponentStoreSelected);
    }

    /// <summary>
    /// Runs DISM's analysis, which takes about ten minutes. Stop cancels it and the last
    /// measurement stays.
    /// </summary>
    [RelayCommand(CanExecute = nameof(CanMeasureComponentStore), IncludeCancelCommand = true)]
    private async Task MeasureComponentStoreAsync(CancellationToken cancellationToken)
    {
        ComponentStoreMeasurement? previous = componentStoreMeasurement;
        ErrorText = string.Empty;
        IsComponentStoreSelected = false;
        CanSelectComponentStore = false;
        ComponentStoreStatusText = formatter.GetString(StringKeys.CleanComponentStoreMeasuring);
        ComponentStoreState = ComponentStoreState.Measuring;

        try
        {
            ShowComponentStore(await engine.MeasureComponentStoreAsync(cancellationToken));
        }
        catch (OperationCanceledException)
        {
            ShowComponentStore(previous);
        }
        catch (Exception exception) when (exception is IOException || exception is UnauthorizedAccessException || exception is InvalidOperationException)
        {
            ErrorText = formatter.Format(StringKeys.CleanMeasureFailed, exception.Message);
            ShowComponentStore(previous);
        }
    }

    private bool CanMeasureComponentStore()
    {
        return State == CleanPageState.Results && ComponentStoreState != ComponentStoreState.Measuring;
    }

    private void ShowResults(CleanScanResult result)
    {
        scan = result;
        review = builder.BuildReviewGroups(result);
        Replace(SafeGroups, builder.BuildSafeGroups(result.Plan));
        Replace(ReviewGroups, review.Groups);

        foreach (CategoryGroupViewModel group in SafeGroups.Concat(ReviewGroups))
        {
            group.ShowTick = IsCustom;
            group.SelectionChanged += OnGroupSelectionChanged;
        }

        List<CleanPlanItem> safeItems = result.Plan.Items.Where(item => !CleanRules.IsReviewKind(item.Kind)).ToList();
        HasSafeItems = safeItems.Count > 0;
        IsComponentStoreSelected = false;

        // A measurement that is still running keeps its state; it shows when it finishes.
        if (ComponentStoreState != ComponentStoreState.Measuring)
            ShowComponentStore(engine.LoadComponentStoreMeasurement());

        SafeSummaryText = HasSafeItems ? formatter.FormatPlural(safeItems.Count, StringKeys.CleanSafeSummaryOne, StringKeys.CleanSafeSummary, DisplayFormatter.FormatNumber(safeItems.Count), formatter.FormatTotalSize(safeItems.Sum(item => item.SizeOnDisk))) : formatter.GetString(StringKeys.CleanNothingSafe);
        UpdateSelection();
        State = CleanPageState.Results;
    }

    private void ShowComponentStore(ComponentStoreMeasurement? measurement)
    {
        componentStoreMeasurement = measurement;

        if (measurement == null)
        {
            ComponentStoreSizeText = string.Empty;
            ComponentStoreStatusText = formatter.GetString(StringKeys.CleanComponentStoreNotMeasured);
            CanSelectComponentStore = false;
            ComponentStoreState = ComponentStoreState.NotMeasured;
            return;
        }

        bool isOld = timeProvider.GetUtcNow() - measurement.MeasuredAt > TimeSpan.FromDays(StaleMeasurementDays);
        ComponentStoreSizeText = formatter.FormatTotalSize(measurement.Finding.SizeOnDisk);
        ComponentStoreStatusText = formatter.Format(isOld ? StringKeys.CleanComponentStoreMeasuredOld : StringKeys.CleanComponentStoreMeasured, formatter.FormatLongDate(measurement.MeasuredAt));
        CanSelectComponentStore = measurement.Finding.SizeOnDisk > 0;
        ComponentStoreState = ComponentStoreState.Measured;
    }

    private void ShowFinished(CleanRun run)
    {
        if (run.Outcome != CleanOutcome.Completed)
        {
            ShowStopped(run.Message ?? string.Empty);
            return;
        }

        IsResultSuccess = true;
        ResultTitle = formatter.GetString(StringKeys.CleanFinishedTitle);
        ResultSummary = formatter.FormatPlural(run.Deleted.Count, StringKeys.CleanFinishedSummaryOne, StringKeys.CleanFinishedSummary, formatter.FormatTotalSize(run.BytesFreed), DisplayFormatter.FormatNumber(run.Deleted.Count));
        ResultDetail = builder.BuildSkippedSentence(run);
        Replace(SkippedGroups, builder.BuildSkippedGroups(run));
        HasSkippedItems = SkippedGroups.Count > 0;
        State = CleanPageState.Finished;
    }

    private void ShowStopped(string reason)
    {
        IsResultSuccess = false;
        ResultTitle = formatter.GetString(StringKeys.CleanStoppedTitle);
        ResultSummary = reason;
        ResultDetail = formatter.GetString(StringKeys.CleanStoppedDetail);
        SkippedGroups.Clear();
        HasSkippedItems = false;
        State = CleanPageState.Finished;
    }

    /// <summary>
    /// The mode, and in Custom the paths of every ticked row.
    /// </summary>
    private CleanSelection CreateSelection()
    {
        return Mode switch
        {
            CleanSelectionMode.Full => CleanSelection.Full,
            CleanSelectionMode.Custom => CleanSelection.Custom(GetTickedPaths()),
            _ => CleanSelection.Quick
        };
    }

    private HashSet<string> GetTickedPaths()
    {
        return new HashSet<string>(SafeGroups.Concat(ReviewGroups).SelectMany(group => group.AllRows).Where(row => row.CanTick && row.IsTicked).Select(row => row.TickPath!), StringComparer.OrdinalIgnoreCase);
    }

    private ComponentStoreChoice CreateComponentStoreChoice()
    {
        return new ComponentStoreChoice(CanSelectComponentStore, CanSelectComponentStore && IsComponentStoreSelected, componentStoreMeasurement?.Finding.SizeOnDisk ?? 0);
    }

    /// <summary>
    /// Works out again what Clean now takes, for the running total and the captions that
    /// follow the mode.
    /// </summary>
    private void UpdateSelection()
    {
        if (scan == null || review == null)
            return;

        CleanSelection selection = CreateSelection();
        HashSet<string> ticked = new HashSet<string>(selection.TickedPaths, StringComparer.OrdinalIgnoreCase);
        CleanPlan selectedPlan = CleanSelector.Select(scan.Plan, selection);
        ComponentStoreChoice componentStore = CreateComponentStoreChoice();
        int count = selectedPlan.Items.Count + (componentStore.IsSelected ? 1 : 0);
        long size = selectedPlan.TotalSizeOnDisk + (componentStore.IsSelected ? componentStore.SizeOnDisk : 0);
        string number = DisplayFormatter.FormatNumber(count);
        string total = formatter.FormatTotalSize(size);
        SelectionText = IsCustom ? formatter.FormatPlural(count, StringKeys.CleanSelectionCustomOne, StringKeys.CleanSelectionCustom, number, total) : formatter.FormatPlural(count, StringKeys.CleanSelectionTotalOne, StringKeys.CleanSelectionTotal, number, total);
        builder.ShowSelection(review, scan.Plan, selection.Mode, ticked);
        HasSelection = selectedPlan.Items.Count > 0;
    }

    private void RefreshLastScan()
    {
        CleanRun? latest = journal.ReadAll().Where(run => run.Mode == CleanMode.Plan).MaxBy(run => run.StartedAt);
        LastScanText = latest != null ? formatter.Format(StringKeys.CleanLastScan, formatter.FormatLongDate(latest.StartedAt)) : formatter.GetString(StringKeys.CleanNotScanned);
    }

    private void UpdateFoundSoFar()
    {
        FoundSoFarText = formatter.Format(StringKeys.CleanFoundSoFar, formatter.FormatTotalSize(foundSafeSize), formatter.FormatTotalSize(foundReviewSize));
    }
    #endregion

    #region Partial Methods
    partial void OnModeIndexChanged(int value)
    {
        foreach (CategoryGroupViewModel group in SafeGroups.Concat(ReviewGroups))
            group.ShowTick = IsCustom;

        UpdateSelection();
    }

    partial void OnIsComponentStoreSelectedChanged(bool value)
    {
        UpdateSelection();
    }

    partial void OnCanSelectComponentStoreChanged(bool value)
    {
        UpdateSelection();
    }
    #endregion

    #region Event Handlers
    private void OnGroupSelectionChanged(object? sender, EventArgs e)
    {
        UpdateSelection();
    }

    private void OnScanProgress(StorageScanProgress progress)
    {
        // Reports are posted, so one can arrive after the scan has ended.
        if (State != CleanPageState.Scanning)
            return;

        if (progress.Step != null)
        {
            scanSteps[progress.Category] = progress.Step;
        }
        else
        {
            scanSteps.Remove(progress.Category);
            foundSafeSize += progress.SafeSizeOnDisk;
            foundReviewSize += progress.ReviewSizeOnDisk;
            UpdateFoundSoFar();
        }

        ProgressValue = progress.TotalCount == 0 ? FullProgress : FullProgress * progress.CompletedCount / progress.TotalCount;

        if (progress.RunningCategories.Count == 0)
        {
            ProgressDetail = formatter.GetString(StringKeys.CleanScanPlanning);
            IsProgressIndeterminate = true;
            return;
        }

        // Name what is still running: a check that says how far it has come first.
        StorageCategory shown = progress.RunningCategories.FirstOrDefault(scanSteps.ContainsKey, progress.RunningCategories[0]);
        string name = builder.GetCategoryName(shown);

        if (scanSteps.TryGetValue(shown, out StorageStepProgress? step) && step.TotalCount > 0)
            ProgressDetail = formatter.Format(StringKeys.CleanScanCheckingFolders, name, step.CompletedCount, step.TotalCount, progress.CompletedCount, progress.TotalCount);
        else
            ProgressDetail = formatter.Format(StringKeys.CleanScanChecking, name, progress.CompletedCount, progress.TotalCount);
    }
    #endregion

    #region Static Methods
    private static void Replace<T>(ObservableCollection<T> collection, IEnumerable<T> items)
    {
        collection.Clear();

        foreach (T item in items)
            collection.Add(item);
    }
    #endregion
}
