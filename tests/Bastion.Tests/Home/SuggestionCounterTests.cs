using Bastion.Catalog;
using Bastion.Core.Enums;
using Bastion.Core.Models;
using Bastion.Core.Services;
using Bastion.Tests.Doubles;
using Bastion.Tests.Fixtures;
using Bastion.Windows.Apps;
using Bastion.Windows.Services;

namespace Bastion.Tests.Home;

/// <summary>
/// The Home suggestions count what the Services, Apps and Startup pages recommend:
/// third-party services that are safe to turn off and not already off, apps not used for
/// 90 days, and turned-on sign-in apps that are neither from Microsoft nor marked Keep.
/// </summary>
public sealed class SuggestionCounterTests : IDisposable
{
    #region Constants
    private const string Asus = "ASUSTeK COMPUTER INC.";
    private const string StartupFixture = "startup-machine";
    #endregion

    #region Static Fields
    private static readonly DateTimeOffset now = new DateTimeOffset(2026, 12, 18, 9, 30, 0, TimeSpan.Zero);
    #endregion

    #region Fields
    private readonly TemporaryFolder folder = new TemporaryFolder();
    private readonly StartupMachine startup = new StartupMachine(StartupFixture);
    private readonly FixedTimeProvider clock = new FixedTimeProvider(now);
    #endregion

    #region Public Methods
    [Fact]
    public void EachCountFollowsThePagesRecommendations()
    {
        FakeServiceHost services = new FakeServiceHost(
            Service("ArmouryCrateService", "ARMOURY CRATE Service", Asus, ServiceStartType.Automatic, ServiceState.Running),
            Service("AsusAppService", "ASUS App Service", Asus, ServiceStartType.Disabled, ServiceState.Stopped),
            Service("ekrn", "ESET Service", "ESET, spol. s r.o.", ServiceStartType.Automatic, ServiceState.Running),
            Service("PCManagerService", "PC Manager Service", "Microsoft Corporation", ServiceStartType.Automatic, ServiceState.Running) with { IsWindowsService = true });
        FakeAppHost apps = new FakeAppHost(
            new InstalledApp { Id = "Desktop:Machine64:Armoury", Name = "Armoury Crate", Publisher = Asus, LastUsed = now.AddDays(-210) },
            new InstalledApp { Id = "Desktop:Machine64:ExitLag", Name = "ExitLag", LastUsed = now.AddDays(-91) },
            new InstalledApp { Id = "Desktop:Machine64:Recent", Name = "ExitLag Beta", LastUsed = now.AddDays(-3) },
            new InstalledApp { Id = "Desktop:User:Claude", Name = "Claude", Publisher = "Anthropic", LastUsed = now.AddDays(-200) },
            new InstalledApp { Id = "Desktop:User:Studio", Name = "Contoso Studio" });
        startup.Tasks.Tasks.Add(new ScheduledTaskInfo { Path = @"\Nord Updater", Name = "Nord Updater", Command = @"C:\Program Files\NordVPN\update.exe", Author = "Nord Security", IsEnabled = true });
        startup.Tasks.Tasks.Add(new ScheduledTaskInfo { Path = @"\Contoso Updater", Name = "Contoso Updater", Command = @"C:\Program Files\Contoso\update.exe", Author = "Contoso", IsEnabled = true, Schedule = TaskSchedule.Daily });
        startup.Tasks.Tasks.Add(new ScheduledTaskInfo { Path = @"\OneDrive Reporting", Name = "OneDrive Reporting", Command = @"C:\Program Files\Microsoft OneDrive\report.exe", Author = "Microsoft Corporation", IsEnabled = true });

        SuggestionCounter counter = Counter(services, apps);

        Assert.Equal(new SuggestionCounts(1, 2, 5), counter.Read());
    }

    [Fact]
    public async Task WithNothingToSuggestTheCountsAreEmptyAsync()
    {
        SuggestionCounter counter = Counter(new FakeServiceHost(), new FakeAppHost());
        StartupManager manager = startup.CreateManager(true);

        foreach (StartupEntry entry in manager.ReadAll().Where(entry => entry.IsEnabled))
            await manager.SetEnabledAsync(entry.Id, false, TestContext.Current.CancellationToken);

        Assert.True(counter.Read().IsEmpty);
    }
    #endregion

    #region Private Methods
    private SuggestionCounter Counter(FakeServiceHost services, FakeAppHost apps)
    {
        RecommendationEngine engine = new RecommendationEngine(new EmbeddedCatalogSource(), new FixedHardwareInventory(new HardwareDevice(HardwareKind.Board, Asus)), clock);
        ServiceManager serviceManager = new ServiceManager(services, services, new ServiceJournal(new FixedAppDataFolder(folder.CreateFolder("services")), TestResets.SetAside()), clock);
        AppManager appManager = new AppManager(apps, apps, new AppJournal(new FixedAppDataFolder(folder.CreateFolder("apps")), TestResets.SetAside()), clock);
        return new SuggestionCounter(serviceManager, appManager, startup.CreateManager(true), engine);
    }
    #endregion

    #region Interface Implementations
    void IDisposable.Dispose()
    {
        ((IDisposable)startup).Dispose();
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
