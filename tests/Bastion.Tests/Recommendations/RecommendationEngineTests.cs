using Bastion.Catalog;
using Bastion.Core.Enums;
using Bastion.Core.Models;
using Bastion.Core.Services;
using Bastion.Tests.Doubles;

namespace Bastion.Tests.Recommendations;

/// <summary>
/// The badge and reason for services and apps come from the shipped catalog and what this
/// PC shows: the hardware in it, which services run and when apps were last used.
/// </summary>
public sealed class RecommendationEngineTests
{
    #region Static Fields
    private static readonly DateTimeOffset now = new DateTimeOffset(2026, 12, 18, 12, 0, 0, TimeSpan.Zero);
    private static readonly HardwareDevice asusBoard = new HardwareDevice(HardwareKind.Board, "ASUSTeK COMPUTER INC.");
    private static readonly HardwareDevice samsungDisk = new HardwareDevice(HardwareKind.Disk, "Samsung SSD 990 PRO 2TB");
    private static readonly HardwareDevice otherDisk = new HardwareDevice(HardwareKind.Disk, "WD_BLACK SN850X 2000GB");
    #endregion

    #region Public Methods
    [Fact]
    public void AWindowsServiceIsAlwaysKeptAsPartOfWindows()
    {
        ServiceInfo spooler = Service("Spooler", "Microsoft Corporation") with { IsWindowsService = true };

        RecommendationResult result = CreateEngine().ForService(spooler, [spooler]);

        Assert.Equal(new RecommendationResult(Recommendation.Keep, RecommendationReason.WindowsComponent, null), result);
    }

    [Fact]
    public void AnUnknownServiceIsYourChoice()
    {
        ServiceInfo helper = Service("ContosoHelper", "Contoso Ltd.");

        RecommendationResult result = CreateEngine().ForService(helper, [helper]);

        Assert.Equal(new RecommendationResult(Recommendation.YourChoice, RecommendationReason.NoInformation, null), result);
    }

    [Fact]
    public void AKnownServiceGetsTheCatalogsRecommendationAndReason()
    {
        ServiceInfo database = Service("postgresql-x64-16", "PostgreSQL Global Development Group");

        RecommendationResult result = CreateEngine().ForService(database, [database]);

        Assert.Equal(Recommendation.StartWhenNeeded, result.Recommendation);
        Assert.Equal(RecommendationReason.Catalog, result.Reason);
        Assert.Equal("A database server for development work.", result.Detail);
    }

    [Fact]
    public void AnAntivirusServiceIsKeptByItsPublisher()
    {
        ServiceInfo antivirus = Service("ekrn", "ESET, spol. s r.o.");

        RecommendationResult result = CreateEngine().ForService(antivirus, [antivirus]);

        Assert.Equal(Recommendation.Keep, result.Recommendation);
    }

    [Fact]
    public void AServiceForHardwareThatIsMissingIsSafeToTurnOff()
    {
        ServiceInfo magician = Service("SamsungMagicianSVC", "Samsung Electronics Co., Ltd.");

        RecommendationResult withoutDrive = CreateEngine(otherDisk).ForService(magician, [magician]);
        RecommendationResult withDrive = CreateEngine(samsungDisk).ForService(magician, [magician]);

        Assert.Equal(new RecommendationResult(Recommendation.SafeToTurnOff, RecommendationReason.HardwareAbsent, "Samsung drive"), withoutDrive);
        Assert.Equal(Recommendation.StartWhenNeeded, withDrive.Recommendation);
    }

    [Fact]
    public void AServiceSafeToTurnOffThatARunningServiceNeedsIsOnlyStartWhenNeeded()
    {
        ServiceInfo crate = Service("ArmouryCrateService", "ASUSTeK Computer Inc.") with { Dependents = ["AsusAppService"] };
        ServiceInfo app = Service("AsusAppService", "ASUSTeK Computer Inc.") with { DisplayName = "ASUS App Service", State = ServiceState.Running };
        ServiceInfo stoppedApp = app with { State = ServiceState.Stopped };

        RecommendationEngine engine = CreateEngine(asusBoard);

        Assert.Equal(new RecommendationResult(Recommendation.StartWhenNeeded, RecommendationReason.NeededByRunningService, "ASUS App Service"), engine.ForService(crate, [crate, app]));
        Assert.Equal(Recommendation.SafeToTurnOff, engine.ForService(crate, [crate, stoppedApp]).Recommendation);
        Assert.Equal("ASUS Armoury Crate", engine.GroupOf(crate));
    }

    [Theory]
    [InlineData(200, Recommendation.SuggestedToRemove, RecommendationReason.NotUsedRecently)]
    [InlineData(10, Recommendation.YourChoice, RecommendationReason.UsedRecently)]
    public void AnAppTheCatalogSuggestsRemovingIsSuggestedOnlyWhenNotUsedFor90Days(int daysSinceUse, Recommendation expected, RecommendationReason reason)
    {
        InstalledApp crate = App("Armoury Crate", "ASUSTeK Computer Inc.") with { LastUsed = now.AddDays(-daysSinceUse) };

        RecommendationResult result = CreateEngine(asusBoard).ForApp(crate);

        Assert.Equal(expected, result.Recommendation);
        Assert.Equal(reason, result.Reason);
    }

    [Fact]
    public void AnAppWhoseUseIsUnknownIsYourChoiceUnlessItsHardwareIsMissing()
    {
        InstalledApp manager = App("Microsoft PC Manager", "Microsoft Corporation");
        InstalledApp magician = App("Samsung Magician", "Samsung Electronics Co., Ltd.");

        RecommendationEngine engine = CreateEngine(otherDisk);

        Assert.Equal(new RecommendationResult(Recommendation.YourChoice, RecommendationReason.NoUsageInformation, null), engine.ForApp(manager));
        Assert.Equal(new RecommendationResult(Recommendation.SuggestedToRemove, RecommendationReason.HardwareAbsent, "Samsung drive"), engine.ForApp(magician));
    }

    [Fact]
    public void KeptAndUnknownAppsAreNeverSuggested()
    {
        InstalledApp claude = App("Claude", "Anthropic") with { LastUsed = now.AddYears(-1) };
        InstalledApp unknown = App("Contoso Notes", "Contoso Ltd.") with { LastUsed = now.AddYears(-1) };

        RecommendationEngine engine = CreateEngine();

        Assert.Equal(new RecommendationResult(Recommendation.Keep, RecommendationReason.Catalog, "You use this app."), engine.ForApp(claude));
        Assert.Equal(new RecommendationResult(Recommendation.YourChoice, RecommendationReason.NoInformation, null), engine.ForApp(unknown));
    }
    #endregion

    #region Static Methods
    private static RecommendationEngine CreateEngine(params HardwareDevice[] devices)
    {
        return new RecommendationEngine(new EmbeddedCatalogSource(), new FixedHardwareInventory(devices), new FixedTimeProvider(now));
    }

    private static ServiceInfo Service(string name, string publisher)
    {
        return new ServiceInfo { Name = name, DisplayName = name, Publisher = publisher, StartType = ServiceStartType.Automatic, State = ServiceState.Running };
    }

    private static InstalledApp App(string name, string publisher)
    {
        return new InstalledApp { Id = "Desktop:" + name, Name = name, Publisher = publisher };
    }
    #endregion
}
