using System.Collections.ObjectModel;
using System.Globalization;
using System.Runtime.InteropServices;
using Bastion.Core.Enums;
using Bastion.Core.Interfaces;
using Bastion.Core.Models;
using Bastion.Presentation.Constants;
using Bastion.Presentation.Enums;
using Bastion.Presentation.Interfaces;
using Bastion.Presentation.Messages;
using Bastion.Presentation.Services;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using CommunityToolkit.Mvvm.Messaging;

namespace Bastion.Presentation.ViewModels;

/// <summary>
/// The Home dashboard: the system drive's free space, the running processes, the last scan,
/// "Scan now", and a "Recommended" list built from the last scan and the suggestions for
/// Services, Apps and Startup, each with the button that acts on it. Shortcuts open the
/// pages behind them. While the page is open, drives and processes refresh every few
/// seconds; everything refreshes as soon as a clean finishes.
/// </summary>
public sealed partial class HomeViewModel : ObservableObject
{
    #region Constants
    private const string ProcessesGlyph = "\uE9F5";
    private const string LastCleanGlyph = "\uE81C";
    private const string CleanGlyph = "\uEA99";
    private const string StartupGlyph = "\uE7E8";
    private const string AppsGlyph = "\uE71D";
    private const string DefaultSystemRoot = @"C:\";
    #endregion

    #region Fields
    private readonly IDriveSummaryProvider driveProvider;
    private readonly IProcessCounter processCounter;
    private readonly ICleanJournal journal;
    private readonly INavigationService navigation;
    private readonly ISuggestionSource suggestionSource;
    private readonly DisplayFormatter formatter;
    private SuggestionCounts? counts;
    private long cleanableBytes;
    private DateTimeOffset cleanableScannedAt;
    #endregion

    #region Bindable Properties
    [ObservableProperty]
    public partial bool HasSuggestionsCard { get; set; }

    [ObservableProperty]
    public partial bool HasNoSuggestions { get; set; }

    [ObservableProperty]
    public partial string ServicesSuggestion { get; set; } = string.Empty;

    [ObservableProperty]
    public partial bool HasServicesSuggestion { get; set; }

    [ObservableProperty]
    public partial string AppsSuggestion { get; set; } = string.Empty;

    [ObservableProperty]
    public partial bool HasAppsSuggestion { get; set; }

    [ObservableProperty]
    public partial string StartupSuggestion { get; set; } = string.Empty;

    [ObservableProperty]
    public partial bool HasStartupSuggestion { get; set; }

    [ObservableProperty]
    public partial string StorageLabel { get; set; } = string.Empty;

    [ObservableProperty]
    public partial string StorageValue { get; set; } = string.Empty;

    [ObservableProperty]
    public partial string StorageFoot { get; set; } = string.Empty;

    [ObservableProperty]
    public partial double StorageUsedPercent { get; set; }

    [ObservableProperty]
    public partial string OtherDrivesText { get; set; } = string.Empty;

    [ObservableProperty]
    public partial bool HasOtherDrives { get; set; }

    [ObservableProperty]
    public partial string LastScanText { get; set; } = string.Empty;

    [ObservableProperty]
    public partial string StartupCanWaitText { get; set; } = string.Empty;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasNoActions))]
    public partial bool HasActions { get; set; }

    [ObservableProperty]
    public partial string ActionsCountText { get; set; } = string.Empty;
    #endregion

    #region Properties
    public ObservableCollection<DriveCardViewModel> Drives { get; } = [];

    public StatCardViewModel Processes { get; }

    public StatCardViewModel LastClean { get; }

    /// <summary>
    /// The "Recommended" lines, largest win first: space to clean, then startup apps,
    /// services and unused apps.
    /// </summary>
    public ObservableCollection<HomeActionViewModel> Actions { get; } = [];

    public bool HasNoActions
    {
        get
        {
            return !HasActions;
        }
    }
    #endregion

    public HomeViewModel(IDriveSummaryProvider driveProvider, IProcessCounter processCounter, ICleanJournal journal, INavigationService navigation, ISuggestionSource suggestionSource, ILocalizedStrings strings, IMessenger messenger)
    {
        this.driveProvider = driveProvider;
        this.processCounter = processCounter;
        this.journal = journal;
        this.navigation = navigation;
        this.suggestionSource = suggestionSource;
        formatter = new DisplayFormatter(strings);
        Processes = new StatCardViewModel { Glyph = ProcessesGlyph, Label = strings.GetString(StringKeys.HomeProcessesLabel) };
        LastClean = new StatCardViewModel { Glyph = LastCleanGlyph, Label = strings.GetString(StringKeys.HomeLastCleanLabel) };
        messenger.Register<HomeViewModel, CleanFinishedMessage>(this, static (recipient, message) => recipient.Refresh());
    }

    #region Public Methods
    /// <summary>
    /// Reads drives, processes and the last clean again.
    /// </summary>
    public void Refresh()
    {
        RefreshDrives();
        RefreshProcesses();
        RefreshLastClean();
    }

    /// <summary>
    /// Counts the suggestions away from the interface thread. The card stays hidden until
    /// the first count, and when the count cannot be read.
    /// </summary>
    public async Task RefreshSuggestionsAsync()
    {
        SuggestionCounts counts;

        try
        {
            counts = await Task.Run(suggestionSource.Read);
        }
        catch (Exception exception) when (exception is UnauthorizedAccessException || exception is IOException || exception is InvalidOperationException || exception is COMException)
        {
            HasSuggestionsCard = false;
            return;
        }

        ShowSuggestions(counts);
    }

    /// <summary>
    /// Reads drives and processes again; the page calls this every few seconds while open.
    /// </summary>
    public void RefreshLiveData()
    {
        RefreshDrives();
        RefreshProcesses();
    }
    #endregion

    #region Private Methods
    [RelayCommand]
    private void ScanNow()
    {
        navigation.NavigateTo(AppPage.Clean, NavigationParameters.StartScan);
    }

    [RelayCommand]
    private void ReviewServices()
    {
        navigation.NavigateTo(AppPage.Services, null);
    }

    [RelayCommand]
    private void ReviewApps()
    {
        navigation.NavigateTo(AppPage.Apps, null);
    }

    [RelayCommand]
    private void ReviewStartup()
    {
        navigation.NavigateTo(AppPage.Startup, null);
    }

    [RelayCommand]
    private void OpenClean()
    {
        navigation.NavigateTo(AppPage.Clean, NavigationParameters.CleanUp);
    }

    [RelayCommand]
    private void OpenLargeFiles()
    {
        navigation.NavigateTo(AppPage.Clean, NavigationParameters.LargeFiles);
    }

    [RelayCommand]
    private void OpenHealth()
    {
        navigation.NavigateTo(AppPage.Health, null);
    }

    [RelayCommand]
    private void OpenMemory()
    {
        navigation.NavigateTo(AppPage.Memory, null);
    }

    [RelayCommand]
    private void AddSubscription()
    {
        navigation.NavigateTo(AppPage.Subscriptions, NavigationParameters.AddSubscription);
    }

    private void BuildActions()
    {
        Actions.Clear();

        if (cleanableBytes > 0)
            Actions.Add(new HomeActionViewModel(CleanGlyph, formatter.Format(StringKeys.HomeActionCleanTitle, formatter.FormatTotalSize(cleanableBytes)), formatter.Format(StringKeys.HomeActionCleanDetail, formatter.FormatShortDate(cleanableScannedAt)), formatter.GetString(StringKeys.HomeActionClean), OpenCleanCommand, "HomeActionClean"));

        if (counts != null && counts.Startup > 0)
            Actions.Add(new HomeActionViewModel(StartupGlyph, StartupSuggestion, formatter.GetString(StringKeys.HomeActionStartupDetail), formatter.GetString(StringKeys.HomeActionReview), ReviewStartupCommand, "HomeReviewStartup"));

        if (counts != null && counts.Services > 0)
            Actions.Add(new HomeActionViewModel(ProcessesGlyph, ServicesSuggestion, formatter.GetString(StringKeys.HomeActionServicesDetail), formatter.GetString(StringKeys.HomeActionReview), ReviewServicesCommand, "HomeReviewServices"));

        if (counts != null && counts.Apps > 0)
            Actions.Add(new HomeActionViewModel(AppsGlyph, AppsSuggestion, formatter.GetString(StringKeys.HomeActionAppsDetail), formatter.GetString(StringKeys.HomeActionReview), ReviewAppsCommand, "HomeReviewApps"));

        HasActions = Actions.Count > 0;
        ActionsCountText = HasActions ? formatter.FormatCount(Actions.Count, StringKeys.HomeActionsCountOne, StringKeys.HomeActionsCount) : string.Empty;
    }

    private void ShowSuggestions(SuggestionCounts counts)
    {
        ServicesSuggestion = formatter.FormatPlural(counts.Services, StringKeys.HomeSuggestionServicesOne, StringKeys.HomeSuggestionServices, counts.Services);
        HasServicesSuggestion = counts.Services > 0;
        AppsSuggestion = formatter.FormatPlural(counts.Apps, StringKeys.HomeSuggestionAppsOne, StringKeys.HomeSuggestionApps, counts.Apps);
        HasAppsSuggestion = counts.Apps > 0;
        StartupSuggestion = formatter.FormatPlural(counts.Startup, StringKeys.HomeSuggestionStartupOne, StringKeys.HomeSuggestionStartup, counts.Startup);
        HasStartupSuggestion = counts.Startup > 0;
        HasNoSuggestions = counts.IsEmpty;
        HasSuggestionsCard = true;
        StartupCanWaitText = counts.Startup > 0 ? formatter.FormatPlural(counts.Startup, StringKeys.HomeStartupCanWaitOne, StringKeys.HomeStartupCanWait, counts.Startup) : formatter.GetString(StringKeys.HomeStartupNoneWait);
        this.counts = counts;
        BuildActions();
    }

    private void RefreshDrives()
    {
        IReadOnlyList<DriveSummary> drives = driveProvider.GetDrives();
        bool sameDrives = drives.Count == Drives.Count && drives.Select(drive => drive.RootPath).SequenceEqual(Drives.Select(card => card.RootPath), StringComparer.OrdinalIgnoreCase);

        if (!sameDrives)
        {
            Drives.Clear();

            foreach (DriveSummary drive in drives)
            {
                Drives.Add(new DriveCardViewModel { RootPath = drive.RootPath });
            }
        }

        for (int index = 0; index < drives.Count; index++)
        {
            Update(Drives[index], drives[index]);
        }

        UpdateStorage(drives);
    }

    /// <summary>
    /// The storage tile shows the drive Windows runs from; the other drives get one line.
    /// </summary>
    private void UpdateStorage(IReadOnlyList<DriveSummary> drives)
    {
        if (drives.Count == 0)
        {
            StorageLabel = formatter.GetString(StringKeys.HomeStorageLabel);
            StorageValue = formatter.GetString(StringKeys.HealthValueMissing);
            StorageFoot = string.Empty;
            StorageUsedPercent = 0;
            OtherDrivesText = string.Empty;
            HasOtherDrives = false;
            return;
        }

        string systemRoot = Path.GetPathRoot(Environment.SystemDirectory) ?? DefaultSystemRoot;
        int systemIndex = Math.Max(0, drives.ToList().FindIndex(drive => string.Equals(drive.RootPath, systemRoot, StringComparison.OrdinalIgnoreCase)));
        DriveSummary system = drives[systemIndex];
        DriveCardViewModel card = Drives[systemIndex];
        StorageLabel = card.Name;
        StorageValue = formatter.FormatWholeSize(system.FreeSpace);
        StorageFoot = formatter.Format(StringKeys.HomeStorageFoot, Math.Round(card.UsedPercent), formatter.FormatWholeSize(system.TotalSize));
        StorageUsedPercent = card.UsedPercent;
        List<string> others = [.. Drives.Where((_, index) => index != systemIndex).Select(other => formatter.Format(StringKeys.HomeOtherDrive, other.Name, other.FreeText))];
        OtherDrivesText = string.Join(formatter.GetString(StringKeys.HomeSeparator), others);
        HasOtherDrives = others.Count > 0;
    }

    private void Update(DriveCardViewModel card, DriveSummary drive)
    {
        string label = string.IsNullOrWhiteSpace(drive.Label) ? formatter.GetString(StringKeys.HomeDriveLocalDisk) : drive.Label;
        long used = Math.Max(0, drive.TotalSize - drive.FreeSpace);
        double usedPercent = drive.TotalSize > 0 ? used * 100d / drive.TotalSize : 0d;

        card.Name = formatter.Format(StringKeys.HomeDriveName, label, drive.RootPath.TrimEnd('\\'));
        card.TotalText = formatter.Format(StringKeys.HomeDriveTotal, formatter.FormatWholeSize(drive.TotalSize));
        card.FreeText = formatter.Format(StringKeys.HomeDriveFree, formatter.FormatWholeSize(drive.FreeSpace));
        card.UsedText = formatter.Format(StringKeys.HomeDriveUsed, Math.Round(usedPercent));
        card.UsedPercent = usedPercent;
    }

    private void RefreshProcesses()
    {
        Processes.Value = processCounter.CountProcesses().ToString(CultureInfo.CurrentCulture);
        Processes.Detail = formatter.GetString(StringKeys.HomeProcessesDetail);
    }

    private void RefreshLastClean()
    {
        IReadOnlyList<CleanRun> runs = journal.ReadAll();
        CleanRun? lastClean = runs.FirstOrDefault(run => run.Mode == CleanMode.Apply && run.Outcome == CleanOutcome.Completed);
        CleanRun? lastScan = runs.FirstOrDefault(run => run.Mode == CleanMode.Plan && run.Plan != null);
        LastScanText = lastScan == null ? formatter.GetString(StringKeys.HomeNotScanned) : formatter.Format(StringKeys.HomeLastScanOn, formatter.FormatShortDate(lastScan.StartedAt));
        bool scanIsNewer = lastScan?.Plan != null && (lastClean == null || lastScan.StartedAt > lastClean.StartedAt);
        cleanableBytes = scanIsNewer ? lastScan!.Plan!.TotalSizeOnDisk : 0;
        cleanableScannedAt = lastScan?.StartedAt ?? default;
        BuildActions();

        if (lastClean != null)
        {
            int cleanedItems = lastClean.Deleted.Count(deletion => deletion.Removed);
            LastClean.Value = formatter.Format(StringKeys.HomeLastCleanFreed, formatter.FormatTotalSize(lastClean.BytesFreed));
            LastClean.Detail = formatter.FormatPlural(cleanedItems, StringKeys.HomeLastCleanOnOne, StringKeys.HomeLastCleanOn, formatter.FormatLongDate(lastClean.StartedAt), DisplayFormatter.FormatNumber(cleanedItems));
            return;
        }

        LastClean.Value = formatter.GetString(StringKeys.HomeNotCleaned);

        if (lastScan?.Plan != null)
            LastClean.Detail = formatter.Format(StringKeys.HomeLastScanFound, formatter.FormatShortDate(lastScan.StartedAt), formatter.FormatTotalSize(lastScan.Plan.TotalSizeOnDisk));
        else
            LastClean.Detail = formatter.GetString(StringKeys.HomeNoScanYet);
    }
    #endregion
}
