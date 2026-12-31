using System.Globalization;
using Bastion.EndToEnd.Machine;
using Bastion.EndToEnd.Running;
using Bastion.EndToEnd.Ui;

namespace Bastion.EndToEnd.Areas;

/// <summary>
/// Sample data mode shows a fictional PC on every page and must leave the real machine
/// alone, even when its buttons are used. The machine is recorded first and compared
/// after the window closes.
/// </summary>
public static class SampleDataSteps
{
    #region Constants
    public const string Area = "Sample data";
    private const string Before = "sample.before";
    private const string BeforeTime = "sample.before-time";
    private const string ServicePrefix = "service:";
    #endregion

    #region Static Fields
    // Each page and a text only the fictional PC shows there.
    private static readonly (string Navigation, string TitleKey)[] pages =
    [
        ("NavHome", "NavHome.Content"),
        ("NavClean", "NavClean.Content"),
        ("NavStartup", "NavStartup.Content"),
        ("NavServices", "NavServices.Content"),
        ("NavApps", "NavApps.Content"),
        ("NavTweaks", "NavTweaks.Content"),
        ("NavMemory", "MemoryUsageLabel.Text"),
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
            new E2EStep("sample-pages", Area, "Starts with --sample-data and shows every page", ShowEveryPage),
            new E2EStep("sample-actions", Area, "Its buttons work on the fictional PC", UseButtons),
            new E2EStep("sample-unchanged", Area, "Nothing on the machine changed", CheckUnchanged),
        ];
    }

    private static Task ShowEveryPage(StepContext context)
    {
        context.Set(BeforeTime, DateTime.UtcNow.ToString("O", CultureInfo.InvariantCulture));
        context.Set(Before, SampleFingerprint.Take(context.Paths));
        BastionApp app = context.StartApp("--sample-data");

        foreach ((string navigation, string titleKey) in pages)
        {
            app.Navigate(navigation);
            app.FindText(context.Text(titleKey));
            context.Pass($"{context.Text(titleKey)} opened");
        }

        app.Navigate("SettingsItem");
        app.Find("ThemeLight");
        app.Navigate("NavStartup");
        app.FindText("Contoso Updater", TimeSpan.FromSeconds(30));
        context.Pass("the fictional PC's startup apps are listed");
        app.Navigate("NavVault");
        app.FindText("GitHub", TimeSpan.FromSeconds(30));
        app.FindText("Fabrikam CI deploy token");
        context.Pass("the fictional vault's items are listed");
        app.Navigate("NavSubscriptions");
        app.FindText("Contoso Stream", TimeSpan.FromSeconds(30));
        app.FindText("Fabrikam Fitness");
        context.Pass("the fictional subscriptions are listed");
        return Task.CompletedTask;
    }

    private static Task UseButtons(StepContext context)
    {
        BastionApp app = context.EnsureApp();
        app.Navigate("NavStartup");
        app.SetToggle(app.Find("StartupToggle", "Contoso Updater", TimeSpan.FromSeconds(30)), false);
        app.Navigate("NavTweaks");
        app.SetToggle(app.Find("TweakToggle", context.Text("Tweak_FileExtensions_Name"), TimeSpan.FromSeconds(30)), true);
        app.Navigate("NavClean");
        app.ClickId("CleanScan");
        app.ClickId("CleanNow", TimeSpan.FromSeconds(60));
        app.WaitForDialog().Confirm();
        app.Find("CleanScanAgain", TimeSpan.FromSeconds(60));
        context.Pass("cleaning the fictional PC finished");
        context.CloseApp();
        return Task.CompletedTask;
    }

    private static Task CheckUnchanged(StepContext context)
    {
        DateTime since = DateTime.Parse(context.Get(BeforeTime), CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind);
        List<string> changed = [];

        foreach ((string key, string before, string after) in SampleFingerprint.Differences(context.Get(Before), SampleFingerprint.Take(context.Paths)))
        {
            // Windows moves some services between automatic and manual start by itself; the
            // System log shows the operating system made those changes, not Bastion.
            if (key.StartsWith(ServicePrefix, StringComparison.Ordinal) && ServiceChanges.OnlyWindowsChanged(key[ServicePrefix.Length..], since))
            {
                context.Note($"Windows itself changed {key[ServicePrefix.Length..]} from {before} to {after} during the step.");
                continue;
            }

            changed.Add($"{key}: {before} -> {after}");
        }

        context.Check(changed.Count == 0, $"Sample data mode changed the machine: {string.Join("; ", changed)}");
        context.Pass("startup entries, services, tweak settings, Bastion's folders and the user's vault and subscription files are as they were");
        return Task.CompletedTask;
    }
    #endregion
}
