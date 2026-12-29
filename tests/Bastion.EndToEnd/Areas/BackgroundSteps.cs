using System.Diagnostics;
using Bastion.EndToEnd.Machine;
using Bastion.EndToEnd.Running;
using Bastion.EndToEnd.Ui;
using FlaUI.Core.AutomationElements;

namespace Bastion.EndToEnd.Areas;

/// <summary>
/// Bastion in the notification area: closing the window hides it and Bastion keeps
/// running, starting it again brings the same window back instead of a second copy, the
/// hide is in Notification history, and the close request still ends it. Then, in sample
/// data mode, Bastion's own cards and the Updates section, which never ask GitHub there.
/// </summary>
public static class BackgroundSteps
{
    #region Constants
    public const string Area = "Background";
    private const string ProcessName = "BastionTweaker";
    private const string ProcessKey = "background.process";
    private const string CardClose = "NotificationCardClose";
    private const string CardDetails = "NotificationCardDetails";
    private const string ImportantTitle = "Automatic scan finished";
    private const string CriticalTitle = "Automatic scans stopped";
    private const int DoNotDisturb = 6;
    private const int FirstQuietState = 2;
    private const int LastQuietState = 4;
    #endregion

    #region Static Fields
    private static readonly TimeSpan hideLimit = TimeSpan.FromSeconds(10);
    private static readonly TimeSpan secondCopyLimit = TimeSpan.FromSeconds(30);
    private static readonly TimeSpan cardLimit = TimeSpan.FromSeconds(30);
    #endregion

    #region Static Methods
    public static IReadOnlyList<E2EStep> Create()
    {
        return
        [
            new E2EStep("background-hide", Area, "Closing the window leaves Bastion running in the notification area", HideWindow),
            new E2EStep("background-single", Area, "Starting Bastion again brings the hidden window back", StartAgain),
            new E2EStep("background-history", Area, "Notification history says Bastion is still running", ShowHistory),
            new E2EStep("background-quit", Area, "The close request ends Bastion", Quit),
            new E2EStep("background-cards", Area, "Bastion's own cards show, open their details and close, or wait while Windows is quiet", ShowCards),
            new E2EStep("background-updates", Area, "Settings finds an update on the fictional PC and shows its notes", ShowUpdates),
        ];
    }

    private static Task HideWindow(StepContext context)
    {
        BastionApp app = context.StartApp();
        int processId = app.ProcessId;
        context.Set(ProcessKey, processId.ToString(System.Globalization.CultureInfo.InvariantCulture));
        app.Window.Patterns.Window.Pattern.Close();
        context.Eventually(() => !HasVisibleWindow(processId), hideLimit, "the window to hide");
        context.Check(!app.HasExited, "Bastion ended when its window closed; it should keep running in the notification area.");
        context.Pass("the window hid and Bastion kept running");
        return Task.CompletedTask;
    }

    private static Task StartAgain(StepContext context)
    {
        int processId = int.Parse(context.Get(ProcessKey), System.Globalization.CultureInfo.InvariantCulture);
        ProcessStartInfo start = new ProcessStartInfo(context.Paths.AppExe) { UseShellExecute = false, WorkingDirectory = Path.GetDirectoryName(context.Paths.AppExe)! };

        using (Process? second = Process.Start(start))
        {
            context.Check(second != null, "Windows did not start the second copy.");
            context.Check(second!.WaitForExit(secondCopyLimit), "The second copy kept running; it should hand over to the first and end.");
        }

        context.Eventually(() => HasVisibleWindow(processId), hideLimit, "the hidden window to come back");
        context.Equal(1, Process.GetProcessesByName(ProcessName).Length, "copies of Bastion running");
        context.App.Find("NavHome");
        context.Pass("the second copy handed over and the first copy's window came back");
        return Task.CompletedTask;
    }

    private static Task ShowHistory(StepContext context)
    {
        BastionApp app = context.App;
        string notice = context.Text("Background_NoticeTitle");
        app.ClickId("NotificationsBell");
        app.WaitFor(() => app.FindInAnyWindow(window => window.FindFirstDescendant(condition => condition.ByName(notice))), cardLimit, $"'{notice}' in Notification history");
        context.Pass($"history lists '{notice}'");
        app.ClickId("NotificationsBell");
        return Task.CompletedTask;
    }

    private static Task Quit(StepContext context)
    {
        context.CloseApp();
        context.Eventually(() => Process.GetProcessesByName(ProcessName).Length == 0, secondCopyLimit, "Bastion to end");
        context.Pass("Bastion ended and left no copy running");
        return Task.CompletedTask;
    }

    private static Task ShowCards(StepContext context)
    {
        BastionApp app = context.StartApp("--sample-data --sample-card --sample-critical-card");
        int quiet = QuietState();

        if (quiet == DoNotDisturb || (quiet >= FirstQuietState && quiet <= LastQuietState))
        {
            ExpectCardsToWait(context, app, quiet);
            return Task.CompletedTask;
        }

        AutomationElement first = FindCard(app, null);
        context.Pass($"the first card shows: {string.Join(" | ", app.Texts(first).Take(3))}");
        app.Click(first.FindFirstDescendant(condition => condition.ByAutomationId(CardClose))!);

        AutomationElement critical = FindCard(app, first);
        AutomationElement? details = critical.FindFirstDescendant(condition => condition.ByAutomationId(CardDetails));
        context.Check(details != null, "The critical card has no Show details.");
        int before = app.Texts(critical).Count;
        app.Click(details!);
        context.Eventually(() => app.Texts(critical).Count > before, hideLimit, "the card's details to open");
        context.Pass("the card that stays opened its details");
        app.Click(critical.FindFirstDescendant(condition => condition.ByAutomationId(CardClose))!);
        context.Eventually(() => app.FindInAnyWindow(window => window.FindFirstDescendant(condition => condition.ByAutomationId(CardClose))) == null, hideLimit, "the cards to close");
        context.Pass("both cards closed");
        context.CloseApp();
        return Task.CompletedTask;
    }

    private static Task ShowUpdates(StepContext context)
    {
        BastionApp app = context.StartApp("--sample-data");
        app.Navigate("SettingsItem");
        AutomationElement check = app.Find("SettingsCheckForUpdates");
        app.BringIntoView(check);
        app.Click(check);
        AutomationElement install = app.Find("SettingsInstallUpdate", cardLimit);
        app.BringIntoView(install);
        app.Find("SettingsUpdateReleasePage");
        context.Pass($"the Updates section shows: {string.Join(" | ", app.Texts(app.Find("SettingsUpdateStatus")).Take(2))}");
        context.CloseApp();
        return Task.CompletedTask;
    }

    /// <summary>
    /// With Do not disturb or a full-screen app, Windows says notifications should wait,
    /// and Bastion's cards wait too: none shows, and both are in Notification history.
    /// </summary>
    private static void ExpectCardsToWait(StepContext context, BastionApp app, int quiet)
    {
        context.Note($"Windows holds notifications back on the test machine (state {quiet}{(quiet == DoNotDisturb ? ", Do not disturb" : ", a full-screen app")}), so the cards are expected to wait.");
        Thread.Sleep(cardLimit / 3);
        context.Check(app.FindInAnyWindow(window => window.FindFirstDescendant(condition => condition.ByAutomationId(CardClose))) == null, "A card showed although Windows holds notifications back.");
        context.Pass("no card showed while Windows was quiet");
        app.ClickId("NotificationsBell");

        foreach (string title in new[] { ImportantTitle, CriticalTitle })
            app.WaitFor(() => app.FindInAnyWindow(window => window.FindFirstDescendant(condition => condition.ByName(title))), cardLimit, $"'{title}' in Notification history");

        context.Pass("both cards are in Notification history");
        app.ClickId("NotificationsBell");
        context.CloseApp();
    }

    private static int QuietState()
    {
        return NativeMethods.SHQueryUserNotificationState(out int state) == 0 ? state : 0;
    }

    /// <summary>
    /// The card window of Bastion's process that is not the one given, waiting for it.
    /// </summary>
    private static AutomationElement FindCard(BastionApp app, AutomationElement? other)
    {
        return app.WaitFor(() => app.Automation.GetDesktop().FindAllChildren(condition => condition.ByProcessId(app.ProcessId)).FirstOrDefault(window => window.FindFirstDescendant(condition => condition.ByAutomationId(CardClose)) != null && (other == null || !Same(window, other))), cardLimit, "a notification card");
    }

    private static bool Same(AutomationElement first, AutomationElement second)
    {
        try
        {
            return first.Properties.NativeWindowHandle.ValueOrDefault == second.Properties.NativeWindowHandle.ValueOrDefault;
        }
        catch (FlaUI.Core.Exceptions.ElementNotAvailableException)
        {
            return false;
        }
    }

    /// <summary>
    /// Whether the process has a visible top-level window; a window hidden to the
    /// notification area has none.
    /// </summary>
    private static bool HasVisibleWindow(int processId)
    {
        using Process process = Process.GetProcessById(processId);
        process.Refresh();
        return process.MainWindowHandle != IntPtr.Zero;
    }
    #endregion
}
