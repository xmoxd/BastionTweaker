using Bastion.Core.Enums;
using Bastion.Core.Models;
using Bastion.Core.Services;
using Bastion.Tests.Doubles;
using Bastion.Tests.Fixtures;
using Bastion.Windows.Services;

namespace Bastion.Tests.Services;

/// <summary>
/// Changing third-party services: start types collect and apply, Start and Stop apply at
/// once, a service a running service needs is never turned off or stopped, Windows
/// services are never touched, and every change is journaled and can be undone.
/// </summary>
public sealed class ServiceManagerTests : IDisposable
{
    #region Constants
    private const string SyncName = "ContosoSync";
    private const string AgentName = "ContosoAgent";
    private const string AgentDisplayName = "Contoso Agent";
    private const string SpoolerName = "Spooler";
    #endregion

    #region Fields
    private readonly TemporaryFolder folder = new TemporaryFolder();
    private readonly FixedTimeProvider clock = new FixedTimeProvider(new DateTimeOffset(2026, 12, 18, 14, 40, 0, TimeSpan.Zero));
    private readonly FakeServiceHost host;
    private readonly ServiceJournal journal;
    private readonly ServiceManager manager;
    #endregion

    public ServiceManagerTests()
    {
        ServiceInfo sync = Service(SyncName, "Contoso Sync", ServiceStartType.Automatic, ServiceState.Running) with { Dependents = [AgentName] };
        ServiceInfo agent = Service(AgentName, AgentDisplayName, ServiceStartType.Manual, ServiceState.Running) with { DependsOn = [SyncName] };
        ServiceInfo spooler = Service(SpoolerName, "Print Spooler", ServiceStartType.Automatic, ServiceState.Running) with { IsWindowsService = true };
        host = new FakeServiceHost(sync, agent, spooler);
        journal = new ServiceJournal(new FixedAppDataFolder(folder.Root), TestResets.SetAside());
        manager = new ServiceManager(host, host, journal, clock);
    }

    #region Public Methods
    [Fact]
    public async Task ChangingTheStartTypeIsJournaledAndUndoPutsItBackAsync()
    {
        ServiceChangeOutcome outcome = await manager.SetStartTypeAsync(SyncName, ServiceStartType.Manual, TestContext.Current.CancellationToken);

        Assert.Equal(ServiceChangeResult.Changed, outcome.Result);
        Assert.Equal(ServiceStartType.Manual, host[SyncName].StartType);
        ServiceChange change = Assert.Single(journal.ReadAll());
        Assert.Equal((ServiceChangeKind.StartType, ServiceStartType.Automatic, ServiceStartType.Manual), (change.Kind, change.WasStartType, change.StartType));
        Assert.Equal("Contoso Sync", change.DisplayName);

        clock.Advance(TimeSpan.FromMinutes(1));
        ServiceChangeOutcome undo = await manager.UndoAsync(change.Id, TestContext.Current.CancellationToken);

        Assert.Equal(ServiceChangeResult.Changed, undo.Result);
        Assert.Equal(ServiceStartType.Automatic, host[SyncName].StartType);
        Assert.Equal(change.Id, journal.ReadAll()[1].RevertsChangeId);
    }

    [Fact]
    public async Task UndoNeverWritesAPreviousStartTypeOutsideTheKnownValuesAsync()
    {
        // A record changed by hand: the start type is a number, not one of the known values.
        string journalFolder = folder.CreateFolder(@"journal\services");
        File.WriteAllText(Path.Join(journalFolder, "20261218T144000000Z-tampered.json"), "{ \"id\": \"tampered\", \"serviceName\": \"ContosoSync\", \"displayName\": \"Contoso Sync\", \"kind\": \"startType\", \"wasStartType\": 7, \"startType\": \"manual\", \"changedAt\": \"2026-12-18T14:40:00+00:00\" }");

        ServiceChangeOutcome undo = await manager.UndoAsync("tampered", TestContext.Current.CancellationToken);

        Assert.NotEqual(ServiceChangeResult.Changed, undo.Result);
        Assert.Equal(ServiceStartType.Automatic, host[SyncName].StartType);
        Assert.Empty(host.Calls);
    }

    [Fact]
    public async Task UndoReadsTheServiceFromTheMachineSoARecordNamingAWindowsServiceIsRefusedAsync()
    {
        ServiceChange tampered = new ServiceChange { Id = "tampered", ServiceName = SpoolerName, DisplayName = "Contoso Sync", Kind = ServiceChangeKind.StartType, WasStartType = ServiceStartType.Disabled, StartType = ServiceStartType.Automatic, ChangedAt = clock.GetUtcNow() };
        journal.Write(tampered);

        ServiceChangeOutcome undo = await manager.UndoAsync(tampered.Id, TestContext.Current.CancellationToken);

        Assert.NotEqual(ServiceChangeResult.Changed, undo.Result);
        Assert.Equal(ServiceStartType.Automatic, host[SpoolerName].StartType);
        Assert.Empty(host.Calls);
    }

    [Fact]
    public async Task AServiceARunningServiceNeedsCannotBeTurnedOffOrStoppedAsync()
    {
        ServiceChangeOutcome off = await manager.SetStartTypeAsync(SyncName, ServiceStartType.Disabled, TestContext.Current.CancellationToken);
        ServiceChangeOutcome stop = await manager.StopAsync(SyncName, TestContext.Current.CancellationToken);
        ServiceChangeOutcome manual = await manager.SetStartTypeAsync(SyncName, ServiceStartType.Manual, TestContext.Current.CancellationToken);

        Assert.Equal(new ServiceChangeOutcome(ServiceChangeResult.NeededByRunningService, AgentDisplayName), off);
        Assert.Equal(new ServiceChangeOutcome(ServiceChangeResult.NeededByRunningService, AgentDisplayName), stop);
        Assert.Equal(ServiceChangeResult.Changed, manual.Result);
        Assert.Equal([$"{SyncName} start type Manual"], host.Calls);
    }

    [Fact]
    public async Task OnceTheDependentHasStoppedTheServiceCanBeTurnedOffAsync()
    {
        await manager.StopAsync(AgentName, TestContext.Current.CancellationToken);

        ServiceChangeOutcome off = await manager.SetStartTypeAsync(SyncName, ServiceStartType.Disabled, TestContext.Current.CancellationToken);

        Assert.Equal(ServiceChangeResult.Changed, off.Result);
        Assert.Equal(ServiceStartType.Disabled, host[SyncName].StartType);
    }

    [Fact]
    public async Task StoppingIsJournaledAndUndoStartsItAgainAsync()
    {
        ServiceChangeOutcome stop = await manager.StopAsync(AgentName, TestContext.Current.CancellationToken);
        ServiceChange change = Assert.Single(journal.ReadAll());

        ServiceChangeOutcome undo = await manager.UndoAsync(change.Id, TestContext.Current.CancellationToken);

        Assert.Equal(ServiceChangeResult.Changed, stop.Result);
        Assert.Equal((ServiceChangeKind.Stop, true, false), (change.Kind, change.WasRunning, change.IsRunning));
        Assert.Equal(ServiceChangeResult.Changed, undo.Result);
        Assert.Equal(ServiceState.Running, host[AgentName].State);
        Assert.Equal([$"{AgentName} stop", $"{AgentName} start"], host.Calls);
    }

    [Fact]
    public async Task WindowsServicesAreNeverChangedAsync()
    {
        ServiceChangeOutcome startType = await manager.SetStartTypeAsync(SpoolerName, ServiceStartType.Manual, TestContext.Current.CancellationToken);
        ServiceChangeOutcome stop = await manager.StopAsync(SpoolerName, TestContext.Current.CancellationToken);

        Assert.Equal(ServiceChangeResult.WindowsService, startType.Result);
        Assert.Equal(ServiceChangeResult.WindowsService, stop.Result);
        Assert.Empty(host.Calls);
        Assert.Empty(journal.ReadAll());
    }

    [Fact]
    public async Task AServiceThatIsOffDoesNotStartAndARefusalIsReportedWithoutAJournalEntryAsync()
    {
        await manager.StopAsync(AgentName, TestContext.Current.CancellationToken);
        await manager.SetStartTypeAsync(AgentName, ServiceStartType.Disabled, TestContext.Current.CancellationToken);
        host.FailingServices.Add(SyncName);

        ServiceChangeOutcome start = await manager.StartAsync(AgentName, TestContext.Current.CancellationToken);
        ServiceChangeOutcome refused = await manager.SetStartTypeAsync(SyncName, ServiceStartType.Manual, TestContext.Current.CancellationToken);

        Assert.Equal(ServiceChangeResult.TurnedOff, start.Result);
        Assert.Equal(new ServiceChangeOutcome(ServiceChangeResult.Failed, FakeServiceHost.RefusalMessage), refused);
        Assert.Equal(2, journal.ReadAll().Count);
    }
    #endregion

    #region Interface Implementations
    void IDisposable.Dispose()
    {
        ((IDisposable)folder).Dispose();
    }
    #endregion

    #region Static Methods
    private static ServiceInfo Service(string name, string displayName, ServiceStartType startType, ServiceState state)
    {
        return new ServiceInfo { Name = name, DisplayName = displayName, Publisher = "Contoso Ltd.", StartType = startType, State = state };
    }
    #endregion
}
