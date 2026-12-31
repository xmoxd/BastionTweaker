using System.Globalization;
using Bastion.Core.Enums;
using Bastion.Core.Models;
using Bastion.Presentation.Constants;
using Bastion.Presentation.Enums;
using Bastion.Presentation.Messages;
using Bastion.Presentation.ViewModels;
using Bastion.Tests.Doubles;
using Bastion.Tests.Fixtures;
using Bastion.Windows.Cleaning;
using CommunityToolkit.Mvvm.Messaging;

namespace Bastion.Tests.Presentation;

/// <summary>
/// Home shows each fixed drive, the running processes and the last clean, in the words
/// of the design. When a clean finishes, the drive cards and the last clean refresh
/// without leaving the page.
/// </summary>
public sealed class HomeViewModelTests : IDisposable
{
    #region Constants
    private const long Gigabyte = 1024L * 1024L * 1024L;
    #endregion

    #region Static Fields
    private static readonly DateTimeOffset scanTime = new DateTimeOffset(2026, 12, 17, 12, 0, 0, TimeSpan.Zero);
    #endregion

    #region Fields
    private readonly TemporaryFolder folder = new TemporaryFolder();
    private readonly CultureInfo originalCulture = CultureInfo.CurrentCulture;
    private readonly FixedDriveSummaryProvider drives = new FixedDriveSummaryProvider();
    private readonly FixedProcessCounter processes = new FixedProcessCounter { Count = 377 };
    private readonly RecordingNavigationService navigation = new RecordingNavigationService();
    private readonly FixedSuggestionSource suggestions = new FixedSuggestionSource();
    private readonly WeakReferenceMessenger messenger = new WeakReferenceMessenger();
    private readonly CleanJournal journal;
    private readonly HomeViewModel home;
    #endregion

    public HomeViewModelTests()
    {
        CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo("en-US");
        journal = new CleanJournal(new FixedAppDataFolder(folder.Root), TestResets.SetAside());
        drives.Drives.Add(new DriveSummary { RootPath = @"C:\", Label = string.Empty, TotalSize = 930 * Gigabyte + Gigabyte / 4, FreeSpace = 354 * Gigabyte });
        drives.Drives.Add(new DriveSummary { RootPath = @"D:\", Label = "Games", TotalSize = 932 * Gigabyte, FreeSpace = 534 * Gigabyte });
        home = new HomeViewModel(drives, processes, journal, navigation, suggestions, new ResourceFileStrings(), messenger);
    }

    #region Public Methods
    [Fact]
    public void EachDriveShowsItsNameSizeFreeSpaceAndShareInUse()
    {
        home.Refresh();

        Assert.Equal(2, home.Drives.Count);
        DriveCardViewModel system = home.Drives[0];
        Assert.Equal("Local Disk (C:)", system.Name);
        Assert.Equal("930 GB in total", system.TotalText);
        Assert.Equal("354 GB free", system.FreeText);
        Assert.Equal("62% used", system.UsedText);
        Assert.Equal("Games (D:)", home.Drives[1].Name);
        Assert.Equal("43% used", home.Drives[1].UsedText);
        Assert.Equal("377", home.Processes.Value);
        Assert.Equal("Running processes", home.Processes.Label);
    }

    [Fact]
    public void BeforeAnyCleanTheLastScanIsShown()
    {
        journal.Write(PlanRun(scanTime, (long)(44.1 * Gigabyte)));

        home.Refresh();

        Assert.Equal("Last clean", home.LastClean.Label);
        Assert.Equal("Not cleaned yet", home.LastClean.Value);
        Assert.Equal("The scan on 17 Dec found 44.1 GB safe to clean", home.LastClean.Detail);
    }

    [Fact]
    public void AFinishedCleanRefreshesTheDrivesAndTheLastClean()
    {
        home.Refresh();
        Assert.Equal("354 GB free", home.Drives[0].FreeText);

        // The clean freed space and was written to the journal; Home was not reopened.
        drives.Drives[0] = new DriveSummary { RootPath = @"C:\", TotalSize = drives.Drives[0].TotalSize, FreeSpace = 398 * Gigabyte };
        CleanRun run = ApplyRun(scanTime.AddDays(1), (long)(43.9 * Gigabyte), 287);
        journal.Write(run);
        messenger.Send(new CleanFinishedMessage(run));

        Assert.Equal("398 GB free", home.Drives[0].FreeText);
        Assert.Equal("57% used", home.Drives[0].UsedText);
        Assert.Equal("43.9 GB freed", home.LastClean.Value);
        Assert.Equal("On 18 Dec 2026, 287 items cleaned", home.LastClean.Detail);
    }

    [Fact]
    public void ScanNowOpensCleanAndStartsAScan()
    {
        home.ScanNowCommand.Execute(null);

        Assert.Equal([(AppPage.Clean, (object?)NavigationParameters.StartScan)], navigation.Navigations);
    }

    /// <summary>
    /// Every button on Home opens a page: the tiles, the trend chart's Details and the six
    /// quick actions. Memory and Processes open Memory, where the apps using memory are.
    /// </summary>
    [Fact]
    public void EveryHomeButtonOpensItsPage()
    {
        home.OpenLargeFilesCommand.Execute(null);
        home.OpenMemoryCommand.Execute(null);
        home.ReviewStartupCommand.Execute(null);
        home.OpenHealthCommand.Execute(null);
        home.OpenCleanCommand.Execute(null);
        home.ReviewServicesCommand.Execute(null);
        home.ReviewAppsCommand.Execute(null);
        home.AddSubscriptionCommand.Execute(null);

        Assert.Equal(
        [
            (AppPage.Clean, (object?)NavigationParameters.LargeFiles),
            (AppPage.Memory, null),
            (AppPage.Startup, null),
            (AppPage.Health, null),
            (AppPage.Clean, NavigationParameters.CleanUp),
            (AppPage.Services, null),
            (AppPage.Apps, null),
            (AppPage.Subscriptions, NavigationParameters.AddSubscription)
        ], navigation.Navigations);
    }

    [Fact]
    public async Task SuggestionsShowOnlyLinesWithACountAndLinkToTheirPagesAsync()
    {
        Assert.False(home.HasSuggestionsCard);
        suggestions.Counts = new SuggestionCounts(4, 1, 0);

        await home.RefreshSuggestionsAsync();

        Assert.True(home.HasSuggestionsCard);
        Assert.False(home.HasNoSuggestions);
        Assert.Equal((true, "4 services are safe to turn off"), (home.HasServicesSuggestion, home.ServicesSuggestion));
        Assert.Equal((true, "1 app hasn't been used for 90 days"), (home.HasAppsSuggestion, home.AppsSuggestion));
        Assert.False(home.HasStartupSuggestion);

        home.ReviewServicesCommand.Execute(null);
        home.ReviewAppsCommand.Execute(null);
        home.ReviewStartupCommand.Execute(null);

        Assert.Equal([AppPage.Services, AppPage.Apps, AppPage.Startup], navigation.Navigations.Select(navigation => navigation.Page));
    }

    [Fact]
    public void TheStorageTileShowsTheWindowsDriveAndTheOthersOnOneLine()
    {
        home.Refresh();

        Assert.Equal(("Local Disk (C:)", "354 GB", "62% used of 930 GB"), (home.StorageLabel, home.StorageValue, home.StorageFoot));
        Assert.Equal((true, "Games (D:): 534 GB free"), (home.HasOtherDrives, home.OtherDrivesText));
    }

    [Fact]
    public async Task RecommendedListsSpaceToCleanThenEachSuggestionWithItsButtonAsync()
    {
        journal.Write(PlanRun(scanTime, (long)(4.1 * Gigabyte)));
        suggestions.Counts = new SuggestionCounts(2, 1, 12);
        home.Refresh();
        await home.RefreshSuggestionsAsync();

        Assert.Equal("Last scan on 17 Dec", home.LastScanText);
        Assert.Equal(["4.1 GB can be cleaned", "12 startup apps can wait until you need them", "2 services are safe to turn off", "1 app hasn't been used for 90 days"], home.Actions.Select(action => action.Title));
        Assert.Equal(("Found by the scan on 17 Dec", "Clean"), (home.Actions[0].Detail, home.Actions[0].ButtonText));
        Assert.Equal(("4 things to do", "12 can wait until you need them"), (home.ActionsCountText, home.StartupCanWaitText));

        home.Actions[0].Command.Execute(null);
        home.Actions[1].Command.Execute(null);
        Assert.Equal([(AppPage.Clean, (object?)NavigationParameters.CleanUp), (AppPage.Startup, (object?)null)], navigation.Navigations);

        journal.Write(ApplyRun(scanTime.AddHours(1), Gigabyte, 3));
        suggestions.Counts = new SuggestionCounts(0, 0, 0);
        home.Refresh();
        await home.RefreshSuggestionsAsync();
        Assert.True(home.HasNoActions);
    }

    [Fact]
    public async Task WithNothingToSuggestTheCardSaysSoAndAFailedReadHidesItAsync()
    {
        suggestions.Counts = new SuggestionCounts(0, 0, 3);
        await home.RefreshSuggestionsAsync();
        Assert.Equal("3 startup apps can wait until you need them", home.StartupSuggestion);

        suggestions.Counts = new SuggestionCounts(0, 0, 0);
        await home.RefreshSuggestionsAsync();
        Assert.True(home.HasSuggestionsCard);
        Assert.True(home.HasNoSuggestions);
        Assert.False(home.HasServicesSuggestion || home.HasAppsSuggestion || home.HasStartupSuggestion);

        suggestions.Failure = new InvalidOperationException("WMI is not available.");
        await home.RefreshSuggestionsAsync();
        Assert.False(home.HasSuggestionsCard);
    }
    #endregion

    #region Static Methods
    private static CleanRun PlanRun(DateTimeOffset time, long size)
    {
        CleanPlan plan = new CleanPlan { Id = Guid.NewGuid().ToString("N"), CreatedAt = time, TotalSizeOnDisk = size };
        return new CleanRun { Id = Guid.NewGuid().ToString("N"), Mode = CleanMode.Plan, Outcome = CleanOutcome.Planned, StartedAt = time, FinishedAt = time, PlanId = plan.Id, Plan = plan };
    }

    private static CleanRun ApplyRun(DateTimeOffset time, long freed, int items)
    {
        List<CleanDeletion> deleted = Enumerable.Range(0, items).Select(index => new CleanDeletion { Path = $@"C:\item{index}", Removed = true, BytesFreed = freed / items }).ToList();
        return new CleanRun { Id = Guid.NewGuid().ToString("N"), Mode = CleanMode.Apply, Outcome = CleanOutcome.Completed, StartedAt = time, FinishedAt = time, Deleted = deleted, BytesFreed = freed };
    }
    #endregion

    #region Interface Implementations
    void IDisposable.Dispose()
    {
        CultureInfo.CurrentCulture = originalCulture;
        ((IDisposable)folder).Dispose();
    }
    #endregion
}
