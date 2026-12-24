using Bastion.Core.Enums;
using Bastion.Core.Models;
using Bastion.Core.Services;
using Bastion.Tests.Doubles;
using Bastion.Tests.Fixtures;
using Bastion.Windows.Apps;

namespace Bastion.Tests.Apps;

/// <summary>
/// An app counts as uninstalled only when it is gone afterwards, and only then is it
/// journaled for History.
/// </summary>
public sealed class AppManagerTests : IDisposable
{
    #region Constants
    private const string StudioId = "Desktop:Machine64:Studio";
    #endregion

    #region Fields
    private readonly TemporaryFolder folder = new TemporaryFolder();
    private readonly FixedTimeProvider clock = new FixedTimeProvider(new DateTimeOffset(2026, 12, 18, 14, 40, 0, TimeSpan.Zero));
    private readonly FakeAppHost host = new FakeAppHost(new InstalledApp { Id = StudioId, Name = "Contoso Studio", Publisher = "Contoso Ltd.", Version = "4.2" });
    private readonly AppJournal journal;
    private readonly AppManager manager;
    #endregion

    public AppManagerTests()
    {
        journal = new AppJournal(new FixedAppDataFolder(folder.Root), TestResets.SetAside());
        manager = new AppManager(host, host, journal, clock);
    }

    #region Public Methods
    [Fact]
    public async Task AnAppThatIsGoneAfterItsUninstallerIsJournaledAsync()
    {
        AppUninstallOutcome outcome = await manager.UninstallAsync(StudioId, TestContext.Current.CancellationToken);

        Assert.Equal(new AppUninstallOutcome(AppUninstallResult.Removed, null), outcome);
        AppChange change = Assert.Single(manager.ReadChanges());
        Assert.Equal((StudioId, "Contoso Studio", "Contoso Ltd.", "4.2", AppKind.Desktop), (change.AppId, change.Name, change.Publisher, change.Version, change.Kind));
        Assert.Equal(clock.GetUtcNow(), change.RemovedAt);
    }

    [Fact]
    public async Task AnAppStillThereAfterItsUninstallerIsNotJournaledAsync()
    {
        host.KeptApps.Add(StudioId);

        AppUninstallOutcome outcome = await manager.UninstallAsync(StudioId, TestContext.Current.CancellationToken);

        Assert.Equal(AppUninstallResult.StillInstalled, outcome.Result);
        Assert.Equal([StudioId], host.Uninstalled);
        Assert.Empty(journal.ReadAll());
    }

    [Fact]
    public async Task AnUninstallerThatCannotRunGivesWindowsReasonAsync()
    {
        host.FailingApps.Add(StudioId);

        AppUninstallOutcome outcome = await manager.UninstallAsync(StudioId, TestContext.Current.CancellationToken);

        Assert.Equal(new AppUninstallOutcome(AppUninstallResult.Failed, FakeAppHost.RefusalMessage), outcome);
        Assert.Empty(journal.ReadAll());
    }

    [Fact]
    public async Task AnAppNoLongerInstalledIsNotFoundAsync()
    {
        AppUninstallOutcome outcome = await manager.UninstallAsync("Desktop:Machine64:Other", TestContext.Current.CancellationToken);

        Assert.Equal(AppUninstallResult.NotFound, outcome.Result);
        Assert.Empty(host.Uninstalled);
    }
    #endregion

    #region Interface Implementations
    void IDisposable.Dispose()
    {
        ((IDisposable)folder).Dispose();
    }
    #endregion
}
