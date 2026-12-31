using System.Diagnostics;
using Bastion.EndToEnd.Running;
using Bastion.EndToEnd.Ui;

namespace Bastion.EndToEnd.Areas;

/// <summary>
/// A short pass over a downloaded release: the app starts on the real machine, every page
/// opens, and a scan finishes. It changes nothing: no clean, no game session, no move. It runs
/// only when asked for by name (Invoke-E2E.ps1 -Package with -Only Published), because the
/// full suite already covers the same pages in depth.
/// </summary>
public static class PublishedSteps
{
    #region Constants
    public const string Area = "Published";
    #endregion

    #region Static Fields
    // Each page and the title it shows, in the order of the navigation pane before the
    // redesign. Tabs are opened through their item, and Health opens from Home.
    private static readonly (string Navigation, string TitleKey)[] pages =
    [
        ("NavHome", "NavHome.Content"),
        ("NavClean", "NavClean.Content"),
        ("NavStartup", "NavStartup.Content"),
        ("NavServices", "NavServices.Content"),
        ("NavApps", "NavApps.Content"),
        ("NavTweaks", "NavTweaks.Content"),
        ("NavGaming", "NavGaming.Content"),
        ("NavMemory", "MemoryUsageLabel.Text"),
        ("NavHealth", "HealthTitle.Text"),
        ("NavUnlock", "NavUnlock.Content"),
        ("NavHistory", "NavHistory.Content"),
        ("NavVault", "NavVault.Content"),
        ("NavSubscriptions", "NavSubscriptions.Content"),
    ];
    #endregion

    #region Static Methods
    public static IReadOnlyList<E2EStep> Create()
    {
        return
        [
            new E2EStep("published-version", Area, "The BastionTweaker.exe under test is a release build with a version", CheckVersion),
            new E2EStep("published-pages", Area, "The downloaded app starts and opens every page", OpenEveryPage),
            new E2EStep("published-scan", Area, "A scan on Clean finishes and shows its results", ScanOnce) { Limit = TimeSpan.FromMinutes(10) },
        ];
    }

    private static Task CheckVersion(StepContext context)
    {
        FileVersionInfo version = FileVersionInfo.GetVersionInfo(context.Paths.AppExe);
        string product = version.ProductVersion ?? string.Empty;
        context.Check(product.Length > 0 && char.IsDigit(product[0]), $"BastionTweaker.exe has no product version ({product}).");
        context.Pass($"BastionTweaker.exe {product}");
        return Task.CompletedTask;
    }

    /// <summary>
    /// Opens each page from the navigation pane and waits for its title, then Settings.
    /// </summary>
    public static void VisitEveryPage(StepContext context, BastionApp app)
    {
        foreach ((string navigation, string titleKey) in pages)
        {
            app.Navigate(navigation);
            app.FindText(context.Text(titleKey), TimeSpan.FromSeconds(30));
            context.Pass($"{context.Text(titleKey)} opened");
        }

        app.Navigate("SettingsItem");
        app.Find("ThemeLight", TimeSpan.FromSeconds(30));
        context.Pass("Settings opened");
    }

    private static Task OpenEveryPage(StepContext context)
    {
        VisitEveryPage(context, context.StartApp());
        return Task.CompletedTask;
    }

    private static Task ScanOnce(StepContext context)
    {
        BastionApp app = context.EnsureApp();
        app.Navigate("NavClean");
        CleanSteps.ScanNow(context, app);
        context.Pass("the scan finished and Clean now is offered; nothing was cleaned");
        context.CloseApp();
        return Task.CompletedTask;
    }
    #endregion
}
