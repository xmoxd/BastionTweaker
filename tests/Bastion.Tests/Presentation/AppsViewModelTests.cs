using System.Globalization;
using Bastion.Catalog;
using Bastion.Core.Enums;
using Bastion.Core.Models;
using Bastion.Core.Services;
using Bastion.Presentation.ViewModels;
using Bastion.Tests.Doubles;
using Bastion.Tests.Fixtures;
using Bastion.Windows.Apps;

namespace Bastion.Tests.Presentation;

/// <summary>
/// The Apps page: desktop and Store apps apart, with size, install date, last use and the
/// recommendation; search and the Suggested to remove filter; and Uninstall, which always
/// asks first and removes the row only when the app is gone.
/// </summary>
public sealed class AppsViewModelTests : IDisposable
{
    #region Constants
    private const long Megabyte = 1024L * 1024L;
    private const string ArmouryId = "Desktop:Machine64:Armoury";
    private const string MagicianId = "Desktop:Machine64:Magician";
    private const string StudioId = "Desktop:Machine64:Studio";
    private const string ClaudeId = "Desktop:User:Claude";
    private const string NotesId = "Store:Contoso.Notes_abc";
    #endregion

    #region Static Fields
    private static readonly DateTimeOffset now = new DateTimeOffset(2026, 12, 18, 12, 0, 0, TimeSpan.Zero);
    #endregion

    #region Fields
    private readonly TemporaryFolder folder = new TemporaryFolder();
    private readonly CultureInfo originalCulture = CultureInfo.CurrentCulture;
    private readonly ScriptedDialogService dialogs = new ScriptedDialogService();
    private readonly FakeAppHost host;
    private readonly AppJournal journal;
    private readonly AppsViewModel apps;
    #endregion

    public AppsViewModelTests()
    {
        CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo("en-US");
        FixedTimeProvider clock = new FixedTimeProvider(now);
        host = new FakeAppHost(
            new InstalledApp { Id = ArmouryId, Name = "Armoury Crate", Publisher = "ASUSTeK Computer Inc.", SizeBytes = 1503 * Megabyte, InstalledOn = new DateOnly(2025, 3, 2), LastUsed = now.AddDays(-210) },
            new InstalledApp { Id = MagicianId, Name = "Samsung Magician", Publisher = "Samsung Electronics Co., Ltd.", SizeBytes = 312 * Megabyte, InstalledOn = new DateOnly(2026, 1, 4), LastUsed = now.AddDays(-1) },
            new InstalledApp { Id = StudioId, Name = "Contoso Studio", SizeBytes = 96 * Megabyte, InstalledOn = new DateOnly(2026, 8, 18) },
            new InstalledApp { Id = ClaudeId, Name = "Claude", Publisher = "Anthropic", InstalledOn = new DateOnly(2026, 10, 9), LastUsed = now },
            new InstalledApp { Id = NotesId, Name = "Contoso Notes", Publisher = "Contoso Ltd.", Kind = AppKind.Store, SizeBytes = 210 * Megabyte, InstalledOn = new DateOnly(2025, 6, 1), LastUsed = now.AddDays(-21) });
        journal = new AppJournal(new FixedAppDataFolder(folder.Root), TestResets.SetAside());
        AppManager manager = new AppManager(host, host, journal, clock);
        RecommendationEngine engine = new RecommendationEngine(new EmbeddedCatalogSource(), new FixedHardwareInventory(new HardwareDevice(HardwareKind.Board, "ASUSTeK COMPUTER INC.")), clock);
        apps = new AppsViewModel(manager, engine, dialogs, new ResourceFileStrings(), clock);
    }

    #region Public Methods
    [Fact]
    public async Task DesktopAndStoreAppsAreShownApartWithTheirDetailsAsync()
    {
        await apps.LoadAsync();

        Assert.Equal(["Armoury Crate", "Claude", "Contoso Studio", "Samsung Magician"], apps.DesktopApps.Select(row => row.Name));
        Assert.Equal("Contoso Notes", Assert.Single(apps.StoreApps).Name);
        Assert.Equal("5 apps · 2.1 GB", apps.CountText);

        AppRowViewModel armoury = Row(ArmouryId);
        Assert.Equal(("1.5 GB · Installed 2 Mar 2025", "Last used 7 months ago"), (armoury.DetailText, armoury.LastUsedText));
        Assert.Equal((Recommendation.SuggestedToRemove, "Suggested to remove"), (armoury.Recommendation, armoury.BadgeText));

        AppRowViewModel magician = Row(MagicianId);
        Assert.Equal(("312 MB · Installed 4 Jan 2026", "Last used yesterday"), (magician.DetailText, magician.LastUsedText));
        Assert.Equal(Recommendation.SuggestedToRemove, magician.Recommendation);

        AppRowViewModel studio = Row(StudioId);
        Assert.Equal(("Last used unknown", "Unknown publisher"), (studio.LastUsedText, studio.Publisher));
        Assert.Equal((Recommendation.YourChoice, "Your choice"), (studio.Recommendation, studio.BadgeText));

        Assert.Equal(("Installed 9 Oct 2026", "Last used today", Recommendation.Keep), (Row(ClaudeId).DetailText, Row(ClaudeId).LastUsedText, Row(ClaudeId).Recommendation));
        Assert.Equal("Last used 3 weeks ago", Row(NotesId).LastUsedText);
    }

    [Fact]
    public async Task TheFilterAndSearchNarrowTheListAsync()
    {
        await apps.LoadAsync();

        apps.ShowSuggestedOnly = true;

        Assert.Equal(["Armoury Crate", "Samsung Magician"], apps.DesktopApps.Select(row => row.Name));
        Assert.True(apps.IsStoreEmpty);
        Assert.Equal("No apps match.", apps.StoreEmptyText);

        apps.ShowSuggestedOnly = false;
        apps.SearchText = "contoso";

        Assert.Equal(["Contoso Studio"], apps.DesktopApps.Select(row => row.Name));
        Assert.Single(apps.StoreApps);
        Assert.Equal("5 apps · 2.1 GB", apps.CountText);
    }

    [Fact]
    public async Task UninstallAsksFirstAndCancelChangesNothingAsync()
    {
        await apps.LoadAsync();
        dialogs.Answer = false;

        await Row(StudioId).UninstallCommand.ExecuteAsync(null);
        await Row(NotesId).UninstallCommand.ExecuteAsync(null);

        Assert.Equal(["Uninstall Contoso Studio?", "Uninstall Contoso Notes?"], dialogs.Asked.Select(asked => asked.Title));
        Assert.Contains("own uninstaller", dialogs.Asked[0].Message, StringComparison.Ordinal);
        Assert.Contains("for your account only", dialogs.Asked[1].Message, StringComparison.Ordinal);
        Assert.Empty(host.Uninstalled);
        Assert.Equal(5, apps.DesktopApps.Count + apps.StoreApps.Count);
    }

    [Fact]
    public async Task AnAppMarkedKeepAsksWithCancelAsTheDefaultAsync()
    {
        await apps.LoadAsync();
        dialogs.Answer = false;

        await Row(ClaudeId).UninstallCommand.ExecuteAsync(null);

        Assert.Equal(["Uninstall Claude?"], dialogs.AskedAgainstAdvice);
        Assert.Equal("Bastion recommends keeping this app. You use this app. An uninstall can't be undone in Bastion.", Assert.Single(dialogs.Asked).Message);
        Assert.Empty(host.Uninstalled);
    }

    [Fact]
    public async Task AnUninstalledAppLeavesTheListAndIsJournaledAsync()
    {
        await apps.LoadAsync();
        dialogs.Answer = true;

        await Row(StudioId).UninstallCommand.ExecuteAsync(null);

        Assert.Equal([StudioId], host.Uninstalled);
        Assert.DoesNotContain(apps.DesktopApps, row => row.App.Id == StudioId);
        Assert.Equal("4 apps · 2.0 GB", apps.CountText);
        Assert.Equal("Contoso Studio", Assert.Single(journal.ReadAll()).Name);
        Assert.False(apps.IsMessageOpen);
    }

    [Fact]
    public async Task AnAppStillInstalledAfterItsUninstallerStaysAndSaysSoAsync()
    {
        await apps.LoadAsync();
        dialogs.Answer = true;
        host.KeptApps.Add(StudioId);

        await Row(StudioId).UninstallCommand.ExecuteAsync(null);

        Assert.Contains(apps.DesktopApps, row => row.App.Id == StudioId);
        Assert.Equal("Contoso Studio is still installed", apps.MessageTitle);
        Assert.Empty(journal.ReadAll());
    }

    [Fact]
    public async Task AnUninstallerThatCannotRunShowsWindowsReasonAsync()
    {
        await apps.LoadAsync();
        dialogs.Answer = true;
        host.FailingApps.Add(StudioId);

        await Row(StudioId).UninstallCommand.ExecuteAsync(null);

        Assert.Equal("Contoso Studio was not uninstalled", apps.MessageTitle);
        Assert.Equal(FakeAppHost.RefusalMessage, apps.MessageText);
    }
    #endregion

    #region Private Methods
    private AppRowViewModel Row(string id)
    {
        return apps.DesktopApps.Concat(apps.StoreApps).Single(row => string.Equals(row.App.Id, id, StringComparison.Ordinal));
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
