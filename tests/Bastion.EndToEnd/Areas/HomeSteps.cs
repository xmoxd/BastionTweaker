using System.Diagnostics;
using Bastion.EndToEnd.Running;
using Bastion.EndToEnd.Ui;
using FlaUI.Core.AutomationElements;

namespace Bastion.EndToEnd.Areas;

/// <summary>
/// Home, the dashboard: the Windows drive's free space and the running processes compared
/// with what Windows reports at the same moment, the last scan before any scan, the order
/// of the navigation pane, and every button and choice on the page, each pressed the way a
/// person presses it and checked to open the page it names. The buttons are pressed in
/// sample data mode, where every card has something in it and nothing on the PC changes.
/// </summary>
public static class HomeSteps
{
    #region Constants
    public const string Area = "Home";
    private const double BytesPerGigabyte = 1024d * 1024d * 1024d;
    private const double FreeSpaceToleranceGigabytes = 1.5;
    private const double ProcessTolerance = 0.15;
    private const string HomeMarker = "HomeScanNow";
    #endregion

    #region Static Fields
    private static readonly TimeSpan PageWait = TimeSpan.FromSeconds(20);

    /// <summary>
    /// Each button on Home, the navigation item that must be selected after pressing it,
    /// the tab within it (or none), and an element only that page shows (or none).
    /// </summary>
    private static readonly (string Button, string Item, string? Tab, string? PageElement)[] buttons =
    [
        ("HomeTileStorage", "NavClean", "TabLargeFiles", null),
        ("HomeTileMemory", "NavOptimize", "NavMemory", "MemoryFreeUp"),
        ("HomeTileProcesses", "NavOptimize", "NavMemory", "MemoryFreeUp"),
        ("HomeTileStartup", "NavApps", "NavStartup", "StartupSearch"),
        ("HomeActionClean", "NavClean", "TabCleanUp", null),
        ("HomeReviewStartup", "NavApps", "NavStartup", "StartupSearch"),
        ("HomeReviewServices", "NavOptimize", "NavServices", "ServicesSearch"),
        ("HomeReviewApps", "NavApps", "TabInstalledApps", "AppsSearch"),
        ("HomeOpenSubscriptions", "NavSubscriptions", null, "SubsViews"),
        ("HomeOpenVault", "NavVault", null, null),
        ("HomeShortcutClean", "NavClean", "TabCleanUp", null),
        ("HomeShortcutLargeFiles", "NavClean", "TabLargeFiles", null),
        ("HomeShortcutStartup", "NavApps", "NavStartup", "StartupSearch"),
        ("HomeShortcutServices", "NavOptimize", "NavServices", "ServicesSearch"),
        ("HomeShortcutApps", "NavApps", "TabInstalledApps", "AppsSearch"),
        ("HomeTrendsDetails", "NavHome", null, "HealthIntro"),
        ("HomeScanNow", "NavClean", "TabCleanUp", null)
    ];

    /// <summary>
    /// Recommended's buttons depend on what the PC has to do; at least one shows.
    /// </summary>
    private static readonly string[] recommended = ["HomeActionClean", "HomeReviewStartup", "HomeReviewServices", "HomeReviewApps"];

    private static readonly string[] trends = ["HomeTrendFreeSpace", "HomeTrendMemory", "HomeTrendProcesses", "HomeTrendStartupApps", "HomeTrendStartupTime"];
    #endregion

    #region Static Methods
    public static IReadOnlyList<E2EStep> Create()
    {
        return
        [
            new E2EStep("home-storage", Area, "The Windows drive tile shows the free space Windows reports", CheckStorage),
            new E2EStep("home-processes", Area, "Running processes match the machine", CheckProcesses),
            new E2EStep("home-last-scan", Area, "Home says no scan was made before the first scan", CheckLastScan),
            new E2EStep("home-navigation", Area, "The navigation pane shows the six main items, then History and Settings", CheckNavigationGroups),
            new E2EStep("home-buttons", Area, "Every button on Home opens the page it names", PressEveryButton),
            new E2EStep("home-trends", Area, "Each trend choice shows its own measure", ChooseEachTrend),
        ];
    }

    private static Task CheckStorage(StepContext context)
    {
        BastionApp app = context.StartApp();
        app.Navigate("NavHome");
        DriveInfo drive = new DriveInfo(Path.GetPathRoot(Environment.SystemDirectory) ?? @"C:\");
        string shown = app.Find("HomeStorageValue", TimeSpan.FromSeconds(30)).Name;
        double free = Number(context, shown, "free space");
        double expected = drive.AvailableFreeSpace / BytesPerGigabyte;
        context.Check(Math.Abs(free - expected) <= FreeSpaceToleranceGigabytes, $"Home shows {shown} free, Windows reports {expected:0.0} GB free on {drive.Name}.");
        context.Pass($"{drive.Name}: Home shows {shown} free, Windows reports {expected:0.0} GB");
        return Task.CompletedTask;
    }

    private static Task CheckProcesses(StepContext context)
    {
        BastionApp app = context.EnsureApp();
        app.Navigate("NavClean");
        app.Navigate("NavHome");
        string text = app.Find("HomeProcessesValue", PageWait).Name;
        int actual = Process.GetProcesses().Length;
        double shown = Number(context, text, "running processes");
        context.Check(Math.Abs(shown - actual) <= Math.Max(5, actual * ProcessTolerance), $"Home shows {shown:0} running processes, Windows reports {actual}.");
        context.Pass($"Home shows {shown:0} running processes, Windows reports {actual}");
        return Task.CompletedTask;
    }

    private static Task CheckLastScan(StepContext context)
    {
        BastionApp app = context.EnsureApp();
        app.Navigate("NavHome");
        context.Equal(context.Text("Home_NotScanned"), app.Find("HomeLastScan", PageWait).Name, "Last scan before any scan");
        context.CloseApp();
        return Task.CompletedTask;
    }

    /// <summary>
    /// The pane shows the six main items in the order of the redesign, with History at the
    /// bottom above Settings.
    /// </summary>
    private static Task CheckNavigationGroups(StepContext context)
    {
        BastionApp app = context.StartApp();

        // A narrow window shows the pane folded, as a person would see it; the pane button opens it.
        if (app.TryFind("NavOptimize") == null && app.TryFind("TogglePaneButton") is AutomationElement toggle)
            app.Click(toggle);

        string[] order = ["NavHome", "NavClean", "NavApps", "NavOptimize", "NavVault", "NavSubscriptions", "NavHistory", "SettingsItem"];
        List<int> tops = [.. order.Select(id => app.Find(id).BoundingRectangle.Top)];

        for (int index = 1; index < tops.Count; index++)
            context.Check(tops[index] > tops[index - 1], $"The navigation pane is not in the order {string.Join(", ", order)}.");

        context.Pass("Home, Clean, Apps, Optimize, Vault and Subscriptions, then History and Settings");
        context.CloseApp();
        return Task.CompletedTask;
    }

    /// <summary>
    /// Presses each button on Home in turn and waits for its page: the navigation item and
    /// tab it names are selected, the page's own element shows, and Home has gone. Add
    /// subscription must open the add form on Subscriptions. A button that does nothing
    /// fails the step by name.
    /// </summary>
    private static Task PressEveryButton(StepContext context)
    {
        BastionApp app = context.StartApp("--sample-data");
        OpenHome(app);
        context.Check(recommended.Any(id => app.TryFind(id) != null), "Recommended shows no button in sample data mode.");

        foreach ((string button, string item, string? tab, string? pageElement) in buttons)
        {
            if (recommended.Contains(button, StringComparer.Ordinal) && app.TryFind(button) == null)
            {
                context.Note($"{button} is not shown: the sample PC has nothing for it to do.");
                continue;
            }

            app.ClickId(button, PageWait);
            app.WaitUntil(() => app.TryFind(HomeMarker) == null && IsSelected(app, item) && (tab == null || IsSelected(app, tab)) && (pageElement == null || app.TryFind(pageElement) != null), PageWait, $"the page {button} opens ({item}{(tab == null ? string.Empty : " > " + tab)})");
            context.Pass($"{button} opened {item}{(tab == null ? string.Empty : " > " + tab)}");
            OpenHome(app);
        }

        app.ClickId("HomeShortcutAddSubscription", PageWait);
        app.Find("SubsName", PageWait);
        context.Check(IsSelected(app, "NavSubscriptions"), "Add subscription did not open Subscriptions.");
        app.ClickId("SubsEditorCancel");
        context.Pass("HomeShortcutAddSubscription opened Subscriptions with the add form");
        context.CloseApp();
        return Task.CompletedTask;
    }

    /// <summary>
    /// Each of the five trend choices shows a different measure in the chart's heading.
    /// </summary>
    private static Task ChooseEachTrend(StepContext context)
    {
        BastionApp app = context.StartApp("--sample-data");
        OpenHome(app);
        List<string> values = [];

        foreach (string trend in trends)
        {
            app.ClickId(trend, PageWait);
            string previous = values.Count == 0 ? string.Empty : values[^1];
            app.WaitUntil(() => IsSelected(app, trend) && app.Find("HomeTrendValue").Name.Length > 0 && !string.Equals(app.Find("HomeTrendValue").Name, previous, StringComparison.Ordinal), PageWait, $"the chart to show {trend}");
            values.Add(app.Find("HomeTrendValue").Name);
        }

        context.Equal(trends.Length, values.Distinct(StringComparer.Ordinal).Count(), "Different measures shown by the trend choices");
        context.Pass($"The trend choices show {string.Join(", ", values)}");
        context.CloseApp();
        return Task.CompletedTask;
    }

    private static void OpenHome(BastionApp app)
    {
        app.Navigate("NavHome");
        app.Find(HomeMarker, PageWait);
    }

    private static bool IsSelected(BastionApp app, string automationId)
    {
        AutomationElement? element = app.TryFind(automationId);
        return element != null && element.Patterns.SelectionItem.TryGetPattern(out FlaUI.Core.Patterns.ISelectionItemPattern? selection) && selection.IsSelected.ValueOrDefault;
    }

    private static double Number(StepContext context, string text, string what)
    {
        double? number = ShownNumbers.First(text);
        context.Check(number != null, $"Home shows no number for the {what}: '{text}'.");
        return number!.Value;
    }
    #endregion
}
