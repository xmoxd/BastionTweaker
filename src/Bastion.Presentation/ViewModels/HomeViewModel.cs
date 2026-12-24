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
/// The Home page: a card per fixed drive, the number of running processes, the last
/// clean, "Scan now" and suggestions that link to Services, Apps and Startup. While the
/// page is open, drives and processes refresh every few seconds; everything refreshes as
/// soon as a clean finishes.
/// </summary>
public sealed partial class HomeViewModel : ObservableObject
{
    #region Constants
    private const string ProcessesGlyph = "\uE9F5";
    private const string LastCleanGlyph = "\uE81C";
    #endregion

    #region Fields
    private readonly IDriveSummaryProvider driveProvider;
    private readonly IProcessCounter processCounter;
    private readonly ICleanJournal journal;
    private readonly INavigationService navigation;
    private readonly ISuggestionSource suggestionSource;
    private readonly DisplayFormatter formatter;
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
    #endregion

    #region Properties
    public ObservableCollection<DriveCardViewModel> Drives { get; } = [];

    public StatCardViewModel Processes { get; }

    public StatCardViewModel LastClean { get; }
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
