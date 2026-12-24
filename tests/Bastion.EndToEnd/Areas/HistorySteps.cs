using System.ServiceProcess;
using Bastion.EndToEnd.Machine;
using Bastion.EndToEnd.Running;
using Bastion.EndToEnd.Ui;
using FlaUI.Core.AutomationElements;

namespace Bastion.EndToEnd.Areas;

/// <summary>
/// History: every change the earlier steps made with Bastion is listed with the right
/// title, found through the search box, and Undo really reverses a tweak and a service
/// start type on the machine.
/// </summary>
public static class HistorySteps
{
    #region Constants
    public const string Area = "History";
    private static readonly TimeSpan PageWait = TimeSpan.FromSeconds(30);
    private static readonly TimeSpan UndoWait = TimeSpan.FromSeconds(30);
    #endregion

    #region Static Methods
    public static IReadOnlyList<E2EStep> Create()
    {
        return
        [
            new E2EStep("history-listed", Area, "Every change made with Bastion in this run is listed", Listed) { Limit = TimeSpan.FromMinutes(10) },
            new E2EStep("history-undo-tweak", Area, "Undo turns a tweak back on the machine", UndoTweak),
            new E2EStep("history-undo-service", Area, "Undo puts a service's start type back on the machine", UndoService),
        ];
    }

    private static BastionApp Open(StepContext context)
    {
        BastionApp app = context.StartApp();
        app.Navigate("NavHistory");
        app.Find("HistorySearch", PageWait);
        return app;
    }

    private static void Search(StepContext context, BastionApp app, string text)
    {
        AutomationElement box = app.Find("HistorySearch");
        AutomationElement input = box.FindFirstDescendant(condition => condition.ByControlType(FlaUI.Core.Definitions.ControlType.Edit)) ?? box;
        app.Type(input, text);
        app.Settle();
    }

    /// <summary>
    /// Searches for the text and waits for a row title that the check accepts.
    /// </summary>
    private static void ExpectRow(StepContext context, BastionApp app, string search, Func<string, bool> isTitle, string what)
    {
        Search(context, app, search);
        app.WaitUntil(() => app.Texts().Any(isTitle), PageWait, $"a History row for {what}");
        context.Pass($"listed: {app.Texts().First(isTitle)}");
    }

    private static Task Listed(StepContext context)
    {
        BastionApp app = Open(context);
        int checkedRows = 0;

        void Expect(string stepId, string search, Func<string, bool> isTitle, string what)
        {
            if (!context.Ran(stepId))
                return;

            ExpectRow(context, app, search, isTitle, what);
            checkedRows++;
        }

        string fileExtensions = context.Text("Tweak_FileExtensions_Name");
        string cleaned = context.Strings.Start("History_Cleaned");
        string turnedOff = context.Strings.Start("History_StartupOff");
        string atSignIn = context.Text("History_StartupOff", "\u0000").Split('\u0000')[1].Trim();
        string changedAlpha = context.Text("History_ServiceStartType", ServiceSteps.AlphaName, "\u0000").Split('\u0000')[0];

        Expect("clean-now", cleaned.Trim(), title => title.StartsWith(cleaned, StringComparison.Ordinal), "Clean now");
        Expect("startup-off", atSignIn, title => title.StartsWith(turnedOff, StringComparison.Ordinal) && title.EndsWith(atSignIn, StringComparison.Ordinal), "a startup entry turned off");
        Expect("services-start-type", ServiceSteps.AlphaName, title => title.StartsWith(changedAlpha, StringComparison.Ordinal), "Alpha's start type");
        Expect("apps-uninstall", "Bastion E2E Test App", title => string.Equals(title, context.Text("History_AppUninstalled", "Bastion E2E Test App"), StringComparison.Ordinal), "the uninstalled test app");
        Expect("tweaks-reset", fileExtensions, title => string.Equals(title, context.Text("History_TweakOn", fileExtensions), StringComparison.Ordinal), "a tweak applied");
        Expect("tweaks-reset", fileExtensions, title => string.Equals(title, context.Text("History_TweakOff", fileExtensions), StringComparison.Ordinal), "a tweak turned back");
        // Closing, ending and stopping name the program or service, not the file it held.
        string closed = context.Strings.Start("History_UnlockClosedApp");
        string ended = context.Strings.Start("History_UnlockEndedProcess");
        string stopped = context.Strings.Start("History_UnlockStoppedService");
        Expect("locked-app", closed.Trim(), title => title.StartsWith(closed, StringComparison.Ordinal), "the app closed from Locked files");
        Expect("locked-app", LockedFileSteps.AppFileName, title => string.Equals(title, context.Text("History_UnlockRecycled", LockedFileSteps.AppFileName), StringComparison.Ordinal), "the file moved to the Recycle Bin");
        Expect("locked-process", ended.Trim(), title => title.StartsWith(ended, StringComparison.Ordinal), "the process ended from Locked files");
        Expect("locked-process", LockedFileSteps.ProcessFileName, title => string.Equals(title, context.Text("History_UnlockDeleted", LockedFileSteps.ProcessFileName), StringComparison.Ordinal), "the file deleted permanently");
        Expect("locked-service", stopped.Trim(), title => title.StartsWith(stopped, StringComparison.Ordinal), "the service stopped from Locked files");
        Expect("locked-restart", LockedFileSteps.RestartFileName, title => string.Equals(title, context.Text("History_UnlockDeleteScheduled", LockedFileSteps.RestartFileName), StringComparison.Ordinal), "the delete queued for the restart");
        Expect("locked-restart-after", LockedFileSteps.RestartFileName, title => string.Equals(title, context.Text("History_UnlockDeletedAtSignIn", LockedFileSteps.RestartFileName), StringComparison.Ordinal), "the delete done after the restart");

        if (checkedRows == 0)
            context.Skip("No step that changes the machine ran before History in this run.");

        context.CloseApp();
        return Task.CompletedTask;
    }

    private static Task UndoTweak(StepContext context)
    {
        TweakSpec tweak = TweakSteps.Catalog(context.Paths).First(candidate => string.Equals(candidate.Id, TweakSteps.FileExtensions, StringComparison.Ordinal));
        string name = context.Text(tweak.NameKey);
        IReadOnlyList<string> before = TweakSteps.Read(tweak);

        BastionApp app = TweakSteps.Open(context);
        context.Check(TweakSteps.Switch(context, app, tweak, true) == null, $"{name} could not be turned on.");
        context.Eventually(() => TweakSteps.IsApplied(tweak), UndoWait, $"{name} to be in place");
        context.CloseApp();

        string title = context.Text("History_TweakOn", name);
        app = Open(context);
        Search(context, app, name);
        context.Note($"Undo: {title}");
        app.Click(app.Find("HistoryUndo", title, PageWait));
        context.Eventually(() => TweakSteps.Read(tweak).SequenceEqual(before), UndoWait, $"{name}'s old value to return");
        app.FindText(context.Text("History_Undone"), PageWait);
        context.Pass("the row now says Undone");
        context.CloseApp();
        return Task.CompletedTask;
    }

    private static Task UndoService(StepContext context)
    {
        if (!ServiceProbe.Exists(ServiceSteps.Alpha))
            context.Skip("The test services are not installed; the Services steps did not run.");

        ServiceStartMode before = ServiceProbe.StartType(ServiceSteps.Alpha);
        string target = before == ServiceStartMode.Automatic ? "Services_StartTypeManual" : "Services_StartTypeAutomatic";
        ServiceStartMode expected = before == ServiceStartMode.Automatic ? ServiceStartMode.Manual : ServiceStartMode.Automatic;

        BastionApp app = context.StartApp();
        app.Navigate("NavServices");
        app.Type(app.Find("ServicesSearch", PageWait), ServiceSteps.AlphaName);
        app.Settle();
        app.Choose(app.Find("ServiceStartType", ServiceSteps.AlphaName, PageWait), context.Text(target));
        app.ClickId("ServicesApply");
        context.Eventually(() => ServiceProbe.StartType(ServiceSteps.Alpha) == expected, UndoWait, $"Alpha to be {expected}");
        context.CloseApp();

        string title = context.Text("History_ServiceStartType", ServiceSteps.AlphaName, context.Text(target));
        app = Open(context);
        Search(context, app, ServiceSteps.AlphaName);
        context.Note($"Undo: {title}");
        app.Click(app.Find("HistoryUndo", title, PageWait));
        context.Eventually(() => ServiceProbe.StartType(ServiceSteps.Alpha) == before, UndoWait, $"Alpha to be {before} again");
        app.FindText(context.Text("History_Undone"), PageWait);
        context.Pass("the row now says Undone");
        context.CloseApp();
        return Task.CompletedTask;
    }
    #endregion
}
