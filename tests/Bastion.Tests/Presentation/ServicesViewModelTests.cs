using Bastion.Catalog;
using Bastion.Core.Enums;
using Bastion.Core.Models;
using Bastion.Core.Services;
using Bastion.Presentation.ViewModels;
using Bastion.Tests.Doubles;
using Bastion.Tests.Fixtures;
using Bastion.Windows.Services;

namespace Bastion.Tests.Presentation;

/// <summary>
/// The Services page: third-party services, groups and Windows services are shown apart;
/// start type changes wait in the Changes bar, Start and Stop act at once, a service a
/// running service needs is never turned off, and a service marked Keep asks first.
/// </summary>
public sealed class ServicesViewModelTests : IDisposable
{
    #region Constants
    private const string SyncName = "ContosoSync";
    private const string AgentName = "ContosoAgent";
    private const string AntivirusName = "ekrn";
    private const string ArmouryName = "ArmouryCrateService";
    private const string AsusAppName = "AsusAppService";
    private const string SpoolerName = "Spooler";
    private const string ArmouryGroup = "ASUS Armoury Crate";
    private const string Asus = "ASUSTeK COMPUTER INC.";
    private const int Automatic = 0;
    private const int Manual = 1;
    private const int Off = 2;
    #endregion

    #region Fields
    private readonly TemporaryFolder folder = new TemporaryFolder();
    private readonly FixedTimeProvider clock = new FixedTimeProvider(new DateTimeOffset(2026, 12, 18, 14, 40, 0, TimeSpan.Zero));
    private readonly ScriptedDialogService dialogs = new ScriptedDialogService();
    private readonly FakeServiceHost host;
    private readonly ServiceJournal journal;
    private readonly ServicesViewModel services;
    #endregion

    public ServicesViewModelTests()
    {
        host = new FakeServiceHost(
            Service(SyncName, "Contoso Sync", "Contoso Ltd.", ServiceStartType.Automatic, ServiceState.Running) with { Dependents = [AgentName] },
            Service(AgentName, "Contoso Agent", "Contoso Ltd.", ServiceStartType.Manual, ServiceState.Running) with { DependsOn = [SyncName] },
            Service(AntivirusName, "ESET Service", "ESET, spol. s r.o.", ServiceStartType.Automatic, ServiceState.Running),
            Service(ArmouryName, "ARMOURY CRATE Service", Asus, ServiceStartType.Automatic, ServiceState.Running),
            Service(AsusAppName, "ASUS App Service", Asus, ServiceStartType.Automatic, ServiceState.Stopped),
            Service(SpoolerName, "Print Spooler", "Microsoft Corporation", ServiceStartType.Automatic, ServiceState.Running) with { IsWindowsService = true });
        journal = new ServiceJournal(new FixedAppDataFolder(folder.Root), TestResets.SetAside());
        ServiceManager manager = new ServiceManager(host, host, journal, clock);
        RecommendationEngine engine = new RecommendationEngine(new EmbeddedCatalogSource(), new FixedHardwareInventory(new HardwareDevice(HardwareKind.Board, Asus)), clock);
        services = new ServicesViewModel(manager, engine, dialogs, new ResourceFileStrings());
    }

    #region Public Methods
    [Fact]
    public async Task ThirdPartyServicesGroupsAndWindowsServicesAreShownApartAsync()
    {
        await services.LoadAsync();

        Assert.Equal(["ARMOURY CRATE Service", "ASUS App Service", "Contoso Agent", "Contoso Sync", "ESET Service"], services.ThirdParty.Select(row => row.Name).Order(StringComparer.Ordinal));
        Assert.Equal("Print Spooler", Assert.Single(services.WindowsServices).Name);
        Assert.Equal("4 of 5 running", services.CountText);
        Assert.Equal("1 service. Shown for information; they can't be changed in this version.", services.WindowsDetailText);

        ServiceGroupViewModel group = Assert.Single(services.Groups);
        Assert.Equal(ArmouryGroup, group.Name);
        Assert.Equal("2 services · 1 running", group.SummaryText);
        Assert.True(services.HasGroups);

        ServiceRowViewModel antivirus = Row(AntivirusName);
        Assert.Equal((Recommendation.Keep, "Keep"), (antivirus.Recommendation, antivirus.BadgeText));
        Assert.Equal((Recommendation.YourChoice, "Your choice"), (Row(SyncName).Recommendation, Row(SyncName).BadgeText));
        Assert.Equal(("Stop", "Start"), (Row(SyncName).ActionText, Row(AsusAppName).ActionText));
    }

    [Fact]
    public async Task AStartTypeChangeWaitsForApplyAndIsJournaledAsync()
    {
        await services.LoadAsync();
        ServiceRowViewModel agent = Row(AgentName);

        agent.StartTypeIndex = Off;

        Assert.True(services.HasChanges);
        Assert.Equal("1 change", services.ChangesText);
        Assert.True(agent.HasPendingChange);
        Assert.Empty(host.Calls);

        await services.ApplyCommand.ExecuteAsync(null);

        Assert.Equal([$"{AgentName} start type Disabled"], host.Calls);
        Assert.False(services.HasChanges);
        Assert.False(agent.HasPendingChange);
        Assert.Equal(Off, agent.StartTypeIndex);
        ServiceChange change = Assert.Single(journal.ReadAll());
        Assert.Equal((ServiceChangeKind.StartType, ServiceStartType.Manual, ServiceStartType.Disabled), (change.Kind, change.WasStartType, change.StartType));
    }

    [Fact]
    public async Task DiscardPutsTheStartTypesBackAsync()
    {
        await services.LoadAsync();
        ServiceRowViewModel agent = Row(AgentName);
        ServiceRowViewModel sync = Row(SyncName);

        agent.StartTypeIndex = Automatic;
        sync.StartTypeIndex = Manual;
        Assert.Equal("2 changes", services.ChangesText);

        services.DiscardCommand.Execute(null);

        Assert.Equal((Manual, Automatic), (agent.StartTypeIndex, sync.StartTypeIndex));
        Assert.False(services.HasChanges);
        Assert.Empty(host.Calls);
    }

    [Fact]
    public async Task ChoosingTheCurrentStartTypeAgainRemovesThePendingChangeAsync()
    {
        await services.LoadAsync();
        ServiceRowViewModel agent = Row(AgentName);

        agent.StartTypeIndex = Automatic;
        agent.StartTypeIndex = Manual;

        Assert.False(services.HasChanges);
        Assert.False(agent.HasPendingChange);
    }

    [Fact]
    public async Task TurningOffAServiceARunningServiceNeedsIsRefusedNamingThatServiceAsync()
    {
        await services.LoadAsync();
        ServiceRowViewModel sync = Row(SyncName);

        sync.StartTypeIndex = Off;

        Assert.True(services.IsMessageOpen);
        Assert.Equal("Can't turn off Contoso Sync", services.MessageTitle);
        Assert.Equal("Contoso Agent is running and depends on it. Stop that service first.", services.MessageText);
        Assert.Equal(Automatic, sync.StartTypeIndex);
        Assert.False(services.HasChanges);
        Assert.Empty(dialogs.AskedAgainstAdvice);
    }

    [Fact]
    public async Task ARefusedChoiceIsPutBackAfterTheDropDownFinishesItsOwnUpdateAsync()
    {
        await services.LoadAsync();
        ServiceRowViewModel sync = Row(SyncName);
        SynchronizationContext? previous = SynchronizationContext.Current;
        QueuedSynchronizationContext window = new QueuedSynchronizationContext();
        List<string> changed = [];
        sync.PropertyChanged += (sender, e) => changed.Add(e.PropertyName ?? string.Empty);
        SynchronizationContext.SetSynchronizationContext(window);

        try
        {
            sync.StartTypeIndex = Off;

            Assert.Equal((Off, 1), (sync.StartTypeIndex, window.Waiting));
            changed.Clear();

            window.RunAll();
        }
        finally
        {
            SynchronizationContext.SetSynchronizationContext(previous);
        }

        Assert.Equal(Automatic, sync.StartTypeIndex);
        Assert.Contains(nameof(ServiceRowViewModel.StartTypeIndex), changed);
        Assert.False(services.HasChanges);
    }

    [Fact]
    public async Task StoppingAServiceARunningServiceNeedsIsRefusedNamingThatServiceAsync()
    {
        await services.LoadAsync();

        await Row(SyncName).StartOrStopCommand.ExecuteAsync(null);

        Assert.Equal("Can't stop Contoso Sync", services.MessageTitle);
        Assert.Equal("Contoso Agent is running and depends on it. Stop that service first.", services.MessageText);
        Assert.Empty(host.Calls);
    }

    [Fact]
    public async Task AServiceMarkedKeepAsksFirstAndCancelChangesNothingAsync()
    {
        await services.LoadAsync();
        ServiceRowViewModel antivirus = Row(AntivirusName);
        dialogs.Answer = false;

        antivirus.StartTypeIndex = Manual;
        await antivirus.StartOrStopCommand.ExecuteAsync(null);

        Assert.Equal(["Change ESET Service to Manual?", "Stop ESET Service?"], dialogs.AskedAgainstAdvice);
        Assert.Equal(Automatic, antivirus.StartTypeIndex);
        Assert.False(services.HasChanges);
        Assert.True(antivirus.IsRunning);
        Assert.Empty(host.Calls);
        Assert.Empty(journal.ReadAll());
    }

    [Fact]
    public async Task AServiceMarkedKeepChangesWhenConfirmedAsync()
    {
        await services.LoadAsync();
        ServiceRowViewModel antivirus = Row(AntivirusName);
        dialogs.Answer = true;

        await antivirus.StartOrStopCommand.ExecuteAsync(null);

        Assert.Equal(["Stop ESET Service?"], dialogs.AskedAgainstAdvice);
        Assert.Equal([$"{AntivirusName} stop"], host.Calls);
        Assert.False(antivirus.IsRunning);
    }

    [Fact]
    public async Task StartAndStopActAtOnceAndAreJournaledAsync()
    {
        await services.LoadAsync();
        ServiceRowViewModel agent = Row(AgentName);

        await agent.StartOrStopCommand.ExecuteAsync(null);

        Assert.Equal([$"{AgentName} stop"], host.Calls);
        Assert.False(agent.IsRunning);
        Assert.Equal("Start", agent.ActionText);
        Assert.Equal("3 of 5 running", services.CountText);
        Assert.False(services.HasChanges);
        ServiceChange change = Assert.Single(journal.ReadAll());
        Assert.Equal((ServiceChangeKind.Stop, true, false), (change.Kind, change.WasRunning, change.IsRunning));

        await agent.StartOrStopCommand.ExecuteAsync(null);

        Assert.True(agent.IsRunning);
        Assert.Equal(2, journal.ReadAll().Count);
    }

    [Fact]
    public async Task StopAllStopsEveryRunningServiceOfTheGroupAsync()
    {
        await services.LoadAsync();
        ServiceGroupViewModel group = Assert.Single(services.Groups);

        await group.StartAllCommand.ExecuteAsync(null);

        Assert.Equal([$"{AsusAppName} start"], host.Calls);
        Assert.Equal("2 services · 2 running", group.SummaryText);

        await group.StopAllCommand.ExecuteAsync(null);

        Assert.Equal([$"{AsusAppName} start", $"{ArmouryName} stop", $"{AsusAppName} stop"], host.Calls);
        Assert.Equal("2 services · 0 running", group.SummaryText);
    }

    [Fact]
    public async Task SearchFiltersByNameOrPublisherAsync()
    {
        await services.LoadAsync();

        services.SearchText = "contoso";

        Assert.Equal(2, services.ThirdParty.Count);
        Assert.Empty(services.WindowsServices);

        services.SearchText = "nothing like this";

        Assert.True(services.IsThirdPartyEmpty);
        Assert.Equal("No services match your search.", services.ThirdPartyEmptyText);

        services.SearchText = string.Empty;

        Assert.Equal(5, services.ThirdParty.Count);
        Assert.False(services.IsThirdPartyEmpty);
    }

    [Fact]
    public async Task AChangeWindowsRefusesIsShownWithItsReasonAsync()
    {
        await services.LoadAsync();
        host.FailingServices.Add(AgentName);

        await Row(AgentName).StartOrStopCommand.ExecuteAsync(null);

        Assert.Equal("Contoso Agent was not changed", services.MessageTitle);
        Assert.Equal(FakeServiceHost.RefusalMessage, services.MessageText);
        Assert.True(Row(AgentName).IsRunning);
    }
    #endregion

    #region Private Methods
    private ServiceRowViewModel Row(string name)
    {
        return services.ThirdParty.Single(row => string.Equals(row.Service.Name, name, StringComparison.Ordinal));
    }
    #endregion

    #region Interface Implementations
    void IDisposable.Dispose()
    {
        ((IDisposable)folder).Dispose();
    }
    #endregion

    #region Static Methods
    private static ServiceInfo Service(string name, string displayName, string publisher, ServiceStartType startType, ServiceState state)
    {
        return new ServiceInfo { Name = name, DisplayName = displayName, Publisher = publisher, StartType = startType, State = state };
    }
    #endregion
}
