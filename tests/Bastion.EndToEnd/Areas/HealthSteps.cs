using Bastion.EndToEnd.Enums;
using Bastion.EndToEnd.Running;
using Bastion.EndToEnd.Ui;
using FlaUI.Core.AutomationElements;

namespace Bastion.EndToEnd.Areas;

/// <summary>
/// Health after the pages before it have changed things: the Clean steps' cleans and the
/// Startup, Services and Tweaks steps' changes each left a snapshot, the first start left the
/// first one, and Before and after compares them. Then Windows restarts: the snapshots are
/// still there afterwards, and the next start of Bastion adds one for the restart, with the
/// start-up time Windows' own diagnostics recorded when it has written it.
/// </summary>
public static class HealthSteps
{
    #region Constants
    public const string Area = "Health";
    private const string RowsKey = "health.rows";
    private const char RowSeparator = '\n';
    private const string Marker = "\u00a7";
    private static readonly TimeSpan PageWait = TimeSpan.FromSeconds(30);
    // Bastion takes the restart snapshot as it starts; Windows writes its start-up record
    // a little after the sign-in, so the tile is given a few minutes before it is a finding.
    private static readonly TimeSpan RestartSnapshotWait = TimeSpan.FromMinutes(2);
    #endregion

    #region Static Methods
    public static IReadOnlyList<E2EStep> Create()
    {
        return
        [
            new E2EStep("health-snapshots", Area, "Health shows the snapshots the earlier changes took, and Before and after", CheckSnapshots),
            new E2EStep("health-restart", Area, "Windows restarts with the snapshots kept", BeforeRestart) { Break = StepBreak.Restart },
            new E2EStep("health-after-restart", Area, "After the restart the snapshots are still there and a new one is taken for the restart", AfterRestart) { Limit = TimeSpan.FromMinutes(8) },
        ];
    }

    private static BastionApp OpenHealth(StepContext context)
    {
        BastionApp app = context.HasApp ? context.App : context.StartApp();
        app.Navigate("NavHealth");
        app.Find("HealthIntro", PageWait);
        app.Settle();
        return app;
    }

    private static List<string> Details(BastionApp app)
    {
        return app.Window.FindAllDescendants(condition => condition.ByAutomationId("HealthSnapshotDetail")).Select(element => element.Properties.Name.ValueOrDefault ?? string.Empty).ToList();
    }

    private static bool StartsWithAny(string text, IEnumerable<string> starts)
    {
        return starts.Any(start => start.Length > 0 && text.StartsWith(start, StringComparison.Ordinal));
    }

    /// <summary>
    /// The start of a text from the resources, up to where its first value goes in.
    /// </summary>
    private static string Start(StepContext context, string key, int values)
    {
        object[] filled = Enumerable.Repeat<object>(Marker, values).ToArray();
        return context.Text(key, filled).Split(Marker)[0];
    }

    /// <summary>
    /// The value under a tile's title, as the page reads in order.
    /// </summary>
    private static string TileValue(BastionApp app, string title)
    {
        IReadOnlyList<string> texts = app.Texts();
        int index = texts.ToList().FindIndex(text => string.Equals(text, title, StringComparison.Ordinal));
        return index >= 0 && index + 1 < texts.Count ? texts[index + 1] : string.Empty;
    }

    private static Task CheckSnapshots(StepContext context)
    {
        BastionApp app = OpenHealth(context);
        List<string> details = Details(app);
        context.Note($"snapshots shown: {string.Join(" | ", details)}");
        context.Check(details.Count >= 2, $"Health shows {details.Count} snapshots; the earlier steps' changes should have left several.");

        string[] cleans = [context.Text("Health_Clean"), Start(context, "Health_CleanFreed", 1), Start(context, "Health_CleansFreed", 2)];
        string[] changes = [.. cleans, context.Text("Health_Startup"), Start(context, "Health_StartupOffOne", 1), Start(context, "Health_StartupOnOne", 1), Start(context, "Health_StartupOff", 1), Start(context, "Health_StartupOn", 1), Start(context, "Health_StartupChanges", 1), context.Text("Health_Service"), Start(context, "Health_ServiceNamed", 1), Start(context, "Health_Services", 1), context.Text("Health_Tweak"), Start(context, "Health_TweakOn", 1), Start(context, "Health_TweakOff", 1), Start(context, "Health_Tweaks", 1)];
        context.Check(details.Any(detail => StartsWithAny(detail, changes)), "None of the snapshots shown was taken after a clean, tweak, startup or service change.");
        context.Pass("snapshots were taken after the earlier changes");

        context.Check(app.TryFind("HealthComparisonIntro") != null && app.TryFind("HealthComparisonEmpty") == null, "Before and after does not compare the first snapshot with the latest.");
        context.Pass("Before and after compares the first snapshot with the latest");

        string processes = TileValue(app, context.Text("Health_ProcessesTitle"));
        context.Check(processes.Length > 0 && processes.All(character => char.IsDigit(character) || char.IsPunctuation(character) || char.IsWhiteSpace(character)), $"Running processes shows '{processes}', not a count.");
        context.Pass($"running processes: {processes}");
        context.Set(RowsKey, string.Join(RowSeparator, details));
        return Task.CompletedTask;
    }

    private static Task BeforeRestart(StepContext context)
    {
        BastionApp app = OpenHealth(context);
        context.Set(RowsKey, string.Join(RowSeparator, Details(app)));
        context.CloseApp();
        context.Pass("the snapshots shown before the restart are noted");
        return Task.CompletedTask;
    }

    private static Task AfterRestart(StepContext context)
    {
        string[] before = (context.TryGet(RowsKey) ?? string.Empty).Split(RowSeparator, StringSplitOptions.RemoveEmptyEntries);
        BastionApp app = OpenHealth(context);
        string restarted = context.Text("Health_Restarted");
        List<string> details = [];
        context.Eventually(() =>
        {
            app.Navigate("NavHome");
            app.Navigate("NavHealth");
            app.Find("HealthIntro", PageWait);
            details = Details(app);
            return details.Count > 0 && string.Equals(details[0], restarted, StringComparison.Ordinal);
        }, RestartSnapshotWait, "a snapshot for the restart at the top of the list");
        context.Note($"snapshots shown: {string.Join(" | ", details)}");
        context.Pass("Bastion took a snapshot after Windows started again");

        // The list shows the newest few; the ones before the restart move down by one.
        List<string> kept = before.Take(details.Count - 1).ToList();
        context.Check(details.Skip(1).Take(kept.Count).SequenceEqual(kept, StringComparer.Ordinal), $"The snapshots before the restart are not all still shown: before [{string.Join(" | ", before)}], after [{string.Join(" | ", details)}].");
        context.Pass("the snapshots from before the restart were kept");

        string startup = TileValue(app, context.Text("Health_StartupTitle"));
        string seconds = context.Text("Health_Seconds", Marker).Split(Marker)[1];

        if (startup.EndsWith(seconds, StringComparison.Ordinal))
            context.Pass($"start-up time from Windows' diagnostics record: {startup}");
        else
            context.Finding($"The start-up time tile reads '{startup}': Windows had not written its diagnostics record for this start when Bastion took the snapshot.");

        AutomationElement? failed = app.TryFind("HealthLoadFailed");
        context.Check(failed == null || !failed.IsOffscreen, "Health says it could not read its snapshots.");
        context.CloseApp();
        return Task.CompletedTask;
    }
    #endregion
}
