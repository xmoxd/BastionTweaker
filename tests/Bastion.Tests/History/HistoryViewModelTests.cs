using System.Globalization;
using Bastion.Core.Enums;
using Bastion.Core.Models;
using Bastion.Core.Services;
using Bastion.Presentation.ViewModels;
using Bastion.Tests.Doubles;
using Bastion.Tests.Fixtures;
using Bastion.Windows.Apps;
using Bastion.Windows.Cleaning;
using Bastion.Windows.Services;
using Bastion.Windows.Unlock;

namespace Bastion.Tests.History;

/// <summary>
/// The History page in the design's words, split into Today and Earlier, with Undo for
/// startup and service changes that puts things back and then shows the change as Undone.
/// </summary>
public sealed class HistoryViewModelTests : IDisposable
{
    #region Constants
    private const string FixtureName = "startup-machine";
    private const string SyncName = "ContosoSync";
    private const string ServiceTitle = "Changed Contoso Sync to Manual";
    private const string StartupTitle = "Turned off Steam at sign-in";
    #endregion

    #region Fields
    private readonly StartupMachine machine = new StartupMachine(FixtureName);
    private readonly TweakMachine tweaks = new TweakMachine();
    private readonly CultureInfo originalCulture = CultureInfo.CurrentCulture;
    private readonly FakeServiceHost host = new FakeServiceHost(new ServiceInfo { Name = SyncName, DisplayName = "Contoso Sync", Publisher = "Contoso Ltd.", StartType = ServiceStartType.Automatic, State = ServiceState.Running });
    private readonly CleanJournal cleans;
    private readonly AppJournal apps;
    private readonly UnlockJournal unlock;
    private readonly StartupManager startup;
    private readonly ServiceManager services;
    private readonly HistoryViewModel history;
    #endregion

    public HistoryViewModelTests()
    {
        CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo("en-US");
        FixedAppDataFolder appData = new FixedAppDataFolder(machine.Folder.CreateFolder("History"));
        cleans = new CleanJournal(appData, TestResets.SetAside());
        apps = new AppJournal(appData, TestResets.SetAside());
        unlock = new UnlockJournal(appData, TestResets.SetAside());
        ServiceJournal serviceJournal = new ServiceJournal(appData, TestResets.SetAside());
        startup = machine.CreateManager(true);
        services = new ServiceManager(host, host, serviceJournal, machine.Time);
        history = new HistoryViewModel(new HistoryReader(cleans, machine.Journal, serviceJournal, apps, tweaks.Journal, unlock), startup, services, tweaks.Manager, new ResourceFileStrings(), machine.Time);
    }

    #region Public Methods
    [Fact]
    public async Task ChangesAreShownInTheDesignsWordsTodayAndEarlierAsync()
    {
        await MakeChangesAsync();

        await history.LoadAsync();

        Assert.Equal("4 changes · newest first", history.CountText);
        Assert.Equal([ServiceTitle, StartupTitle], history.Today.Select(row => row.Title));
        Assert.Equal(["Services · was Automatic", "Startup · Registry, this user"], history.Today.Select(row => row.DetailText));
        Assert.All(history.Today, row => Assert.True(row.CanUndo));
        Assert.Equal(history.Today[0].Entry.At.ToLocalTime().ToString("HH:mm", CultureInfo.CurrentCulture), history.Today[0].TimeText);

        Assert.Equal(["Cleaned 4.8 GB of caches and temporary files", "Uninstalled Contoso Studio"], history.Earlier.Select(row => row.Title));
        Assert.Equal(["Clean · 3 files deleted", "Apps · the app's own uninstaller"], history.Earlier.Select(row => row.DetailText));
        Assert.All(history.Earlier, row => Assert.Equal((false, "Can't be undone"), (row.CanUndo, row.StateText)));
        Assert.Equal(history.Earlier[0].Entry.At.ToLocalTime().ToString("ddd d MMM, HH:mm", CultureInfo.CurrentCulture), history.Earlier[0].TimeText);
    }

    [Fact]
    public async Task UndoingAServiceChangePutsTheStartTypeBackAndShowsUndoneAsync()
    {
        await MakeChangesAsync();
        await history.LoadAsync();

        await Row(ServiceTitle).UndoCommand.ExecuteAsync(null);

        Assert.Equal(ServiceStartType.Automatic, host[SyncName].StartType);
        Assert.Equal((false, "Undone"), (Row(ServiceTitle).CanUndo, Row(ServiceTitle).StateText));
        Assert.Equal("4 changes · newest first", history.CountText);
        Assert.False(history.IsMessageOpen);
    }

    [Fact]
    public async Task UndoingAStartupChangeTurnsTheEntryBackOnAsync()
    {
        await MakeChangesAsync();
        await history.LoadAsync();

        await Row(StartupTitle).UndoCommand.ExecuteAsync(null);

        Assert.Equal(2, machine.ReadApproval(RegistryRoot.CurrentUser, "Run", "Steam")![0]);
        Assert.Equal("Undone", Row(StartupTitle).StateText);
    }

    [Fact]
    public async Task AnUndoWindowsRefusesSaysWhyAsync()
    {
        await MakeChangesAsync();
        await history.LoadAsync();
        host.FailingServices.Add(SyncName);

        await Row(ServiceTitle).UndoCommand.ExecuteAsync(null);

        Assert.Equal("Couldn't undo: " + ServiceTitle, history.MessageTitle);
        Assert.Equal(FakeServiceHost.RefusalMessage, history.MessageText);
        Assert.True(Row(ServiceTitle).CanUndo);
    }

    [Fact]
    public async Task ATweakCanBeUndoneFromHistoryAndADeletionCantAsync()
    {
        const string extensionsTitle = "Tweak applied: Show file name extensions";
        await tweaks.Manager.TurnOnAsync("file-explorer.file-name-extensions", TestContext.Current.CancellationToken);
        unlock.Write(new UnlockChange { Id = "deleted", Kind = UnlockChangeKind.Deleted, Subject = @"C:\Users\alex\Downloads\report.tmp", ChangedAt = tweaks.Time.GetUtcNow().AddMinutes(1) });
        await history.LoadAsync();

        HistoryRowViewModel deleted = Row("Deleted report.tmp");
        Assert.Equal(("Locked files · C:\\Users\\alex\\Downloads\\report.tmp", false, "Can't be undone"), (deleted.DetailText, deleted.CanUndo, deleted.StateText));
        Assert.Equal(("Tweaks", true), (Row(extensionsTitle).DetailText, Row(extensionsTitle).CanUndo));

        await Row(extensionsTitle).UndoCommand.ExecuteAsync(null);

        Assert.Equal(TweakMachine.Dword(1), tweaks.Registry.ReadValue(RegistryRoot.CurrentUser, TweakMachine.ExplorerAdvanced, "HideFileExt"));
        Assert.Equal("Undone", Row(extensionsTitle).StateText);
    }

    [Fact]
    public async Task SearchNarrowsTheListAsync()
    {
        await MakeChangesAsync();
        await history.LoadAsync();

        history.SearchText = "steam";

        Assert.Equal([StartupTitle], history.Today.Select(row => row.Title));
        Assert.False(history.HasEarlier);

        history.SearchText = "nothing like this";

        Assert.True(history.IsEmpty);
        Assert.Equal("No changes match your search.", history.EmptyText);
    }

    [Fact]
    public async Task WithNoChangesThePageSaysWhereTheyWillShowAsync()
    {
        await history.LoadAsync();

        Assert.True(history.IsEmpty);
        Assert.Equal("Changes you make with Bastion show here.", history.EmptyText);
        Assert.Equal("0 changes · newest first", history.CountText);
    }
    #endregion

    #region Private Methods
    private async Task MakeChangesAsync()
    {
        cleans.Write(HistoryReaderTests.Clean(HistoryReaderTests.CleanedId, CleanMode.Apply, CleanOutcome.Completed, machine.Now.AddDays(-2)));
        apps.Write(new AppChange { Id = "studio", AppId = "Desktop:Machine64:Studio", Name = "Contoso Studio", RemovedAt = machine.Now.AddDays(-3) });
        await startup.SetEnabledAsync("RegistryCurrentUser:Steam", false, TestContext.Current.CancellationToken);
        machine.Time.Advance(TimeSpan.FromMinutes(1));
        await services.SetStartTypeAsync(SyncName, ServiceStartType.Manual, TestContext.Current.CancellationToken);
        machine.Time.Advance(TimeSpan.FromMinutes(1));
    }

    private HistoryRowViewModel Row(string title)
    {
        return history.Today.Concat(history.Earlier).Single(row => string.Equals(row.Title, title, StringComparison.Ordinal));
    }
    #endregion

    #region Interface Implementations
    void IDisposable.Dispose()
    {
        CultureInfo.CurrentCulture = originalCulture;
        ((IDisposable)machine).Dispose();
        ((IDisposable)tweaks).Dispose();
    }
    #endregion
}
