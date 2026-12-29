using System.Diagnostics;
using System.Drawing;
using System.Globalization;
using System.Runtime.InteropServices;
using System.Text.RegularExpressions;
using Bastion.EndToEnd.Enums;
using Bastion.EndToEnd.Machine;
using Bastion.EndToEnd.Running;
using Bastion.EndToEnd.Ui;
using FlaUI.Core.AutomationElements;
using FlaUI.Core.Definitions;
using FlaUI.Core.Input;
using FlaUI.Core.WindowsAPI;
using FlaUI.UIA3;
using Microsoft.Win32;

namespace Bastion.EndToEnd.Areas;

/// <summary>
/// Settings: a build folder Bastion then scans, an exclusion it then skips, the theme, the
/// accent button's contrast, the copy the setup program installed for all users, the automatic scans (the sign-in
/// task with its notification after a real sign-out, the weekly task with automatic
/// cleaning, run now) and, at the very end, uninstalling the way Installed apps does.
/// </summary>
public static class SettingsSteps
{
    #region Constants
    public const string Area = "Settings";
    private const string BastionAppId = "BastionTweaker.Bastion";
    private const string SafeList = "CleanSafeGroups";
    private const string ShowButtonStart = "Show ";
    private const string SignInMarkKey = "settings.signin.since";
    private const double MinimumTextContrast = 4.5;
    private const double DarkLimit = 0.2;
    private const double LightLimit = 0.6;
    private static readonly TimeSpan PageWait = TimeSpan.FromSeconds(30);
    private static readonly TimeSpan InstallLimit = TimeSpan.FromMinutes(10);
    private static readonly TimeSpan TaskRunLimit = TimeSpan.FromMinutes(15);
    private static readonly TimeSpan NotificationLimit = TimeSpan.FromSeconds(45);
    private static readonly TimeSpan NotificationLook = TimeSpan.FromSeconds(10);
    #endregion

    #region Static Methods
    public static IReadOnlyList<E2EStep> CreateBeforeLockedFiles()
    {
        return
        [
            new E2EStep("settings-build-folder", Area, "An added build folder is scanned by Clean", BuildFolder) { Limit = TimeSpan.FromMinutes(10) },
            new E2EStep("settings-exclusion", Area, "An excluded folder is left out of Clean, and both folders can be removed", Exclusion) { Limit = TimeSpan.FromMinutes(10) },
            new E2EStep("settings-theme", Area, "Light and Dark change the window and are kept after a restart of Bastion", Theme),
            new E2EStep("settings-accent", Area, "Text on the accent button is readable in both themes", AccentContrast),
            new E2EStep("settings-install", Area, "Bastion is installed for all users by the setup program, where only administrators can change it", Install) { Limit = InstallLimit + TimeSpan.FromMinutes(2) },
            new E2EStep("settings-scans-on", Area, "From the installed copy, the automatic scans create their tasks; then the user signs out", ScansOn) { Break = StepBreak.SignOut },
            new E2EStep("settings-scan-sign-in", Area, "A minute after signing in, the scan runs and shows its notification", ScanAtSignIn) { Limit = TaskRunLimit },
            new E2EStep("settings-scan-weekly", Area, "The weekly task, run now, scans and cleans the safe items", ScanWeekly) { Limit = TaskRunLimit },
            new E2EStep("settings-scans-off", Area, "Turning the scans off removes their tasks", ScansOff),
        ];
    }

    public static IReadOnlyList<E2EStep> CreateUninstall()
    {
        return [new E2EStep("settings-uninstall", Area, "Uninstalling from Installed apps removes Bastion, its tasks and its shortcut", Uninstall) { Limit = TimeSpan.FromMinutes(10) }];
    }

    private static string Builds(StepContext context)
    {
        return context.Paths.WorkPath("builds");
    }

    private static string Project(StepContext context)
    {
        return Path.Join(Builds(context), "Gadget");
    }

    private static string BinFolder(StepContext context)
    {
        return Path.Join(Project(context), "bin");
    }

    private static BastionApp OpenSettings(StepContext context, string? exe = null)
    {
        BastionApp app = exe == null ? context.StartApp() : context.StartAppFrom(exe);
        app.Navigate("SettingsItem");
        app.Find("ThemeLight", PageWait);
        return app;
    }

    private static void AddFolder(StepContext context, BastionApp app, string buttonId, string folder)
    {
        context.Note($"{buttonId}: {folder}");
        app.ClickId(buttonId);
        FolderPicker.Choose(app, folder);
        app.Find("SettingsRemoveFolder", folder, PageWait);
        context.Pass($"{folder} is listed");
    }

    private static void RemoveFolder(StepContext context, BastionApp app, string folder)
    {
        context.Note($"remove {folder}");
        app.Click(app.Find("SettingsRemoveFolder", folder, PageWait));
        app.WaitUntil(() => app.TryFind("SettingsRemoveFolder", folder) == null, PageWait, $"{folder} to leave the list");
    }

    private static bool BuildOutputShows(StepContext context, BastionApp app, string folder)
    {
        app.Navigate("NavClean");
        CleanSteps.ScanNow(context, app);
        return CategoryGroups.GroupNames(app, SafeList).Contains(context.Text("Clean_GroupBuildOutput")) && CategoryGroups.Shows(app, SafeList, context.Text("Clean_GroupBuildOutput"), ShowButtonStart, folder);
    }

    private static Task BuildFolder(StepContext context)
    {
        Seed.Remove(Builds(context));
        Seed.Text(Path.Join(Project(context), "Gadget.csproj"), "<Project Sdk=\"Microsoft.NET.Sdk\" />");
        Seed.File(Path.Join(BinFolder(context), @"Debug\Gadget.dll"), 21);
        Seed.Text(Path.Join(Project(context), @"obj\project.assets.json"), "{ \"version\": 3 }");
        Seed.GiveToUser(Builds(context));

        BastionApp app = OpenSettings(context);
        context.Check(!BuildOutputShows(context, app, BinFolder(context)), $"{BinFolder(context)} is found before its folder is added; the test needs a folder Clean does not look in by default.");
        app.Navigate("SettingsItem");
        AddFolder(context, app, "SettingsAddBuildFolder", Builds(context));
        context.Check(BastionInstall.ReadDataFile("app.json").Contains(Builds(context).Replace("\\", "\\\\", StringComparison.Ordinal), StringComparison.OrdinalIgnoreCase), "The build folder was not saved in Bastion's settings.");
        context.Check(BuildOutputShows(context, app, BinFolder(context)), $"{BinFolder(context)} is not in Build output after adding {Builds(context)}.");
        context.Pass("the project's bin folder is found in the added build folder");
        context.CloseApp();
        return Task.CompletedTask;
    }

    private static Task Exclusion(StepContext context)
    {
        BastionApp app = OpenSettings(context);
        AddFolder(context, app, "SettingsAddExclusion", Project(context));
        context.Check(!BuildOutputShows(context, app, BinFolder(context)), $"{BinFolder(context)} is still offered although {Project(context)} is excluded.");
        context.Pass("the excluded project is left out");

        app.Navigate("SettingsItem");
        RemoveFolder(context, app, Project(context));
        RemoveFolder(context, app, Builds(context));
        context.CloseApp();

        app = OpenSettings(context);
        context.Check(app.TryFind("SettingsRemoveFolder", Project(context)) == null && app.TryFind("SettingsRemoveFolder", Builds(context)) == null, "A removed folder is listed again after reopening Bastion.");
        context.Check(!BastionInstall.ReadDataFile("exclusions.json").Contains("Gadget", StringComparison.OrdinalIgnoreCase), "The removed exclusion is still saved.");
        context.CloseApp();
        Seed.Remove(Builds(context));
        return Task.CompletedTask;
    }

    private static double WindowLuminance(BastionApp app)
    {
        app.Settle();
        using Bitmap picture = Pixels.Capture(app.Window);
        return Pixels.AverageLuminance(picture);
    }

    private static Task Theme(StepContext context)
    {
        BastionApp app = OpenSettings(context);
        app.ClickId("ThemeDark");
        double dark = WindowLuminance(app);
        context.Check(dark < DarkLimit, $"The window is not dark after choosing Dark (luminance {dark:0.00}).");
        context.CloseApp();

        app = OpenSettings(context);
        context.Check(app.Find("ThemeDark").Patterns.SelectionItem.Pattern.IsSelected.Value, "Dark is not selected after restarting Bastion.");
        context.Check(WindowLuminance(app) < DarkLimit, "The window is not dark after restarting Bastion.");
        context.Pass($"Dark is kept (luminance {dark:0.00})");

        app.ClickId("ThemeLight");
        double light = WindowLuminance(app);
        context.Check(light > LightLimit, $"The window is not light after choosing Light (luminance {light:0.00}).");
        context.CloseApp();

        app = OpenSettings(context);
        context.Check(app.Find("ThemeLight").Patterns.SelectionItem.Pattern.IsSelected.Value, "Light is not selected after restarting Bastion.");
        context.Pass($"Light is kept (luminance {light:0.00})");
        app.ClickId("ThemeSystem");
        context.CloseApp();
        return Task.CompletedTask;
    }

    private static Task AccentContrast(StepContext context)
    {
        List<string> results = [];

        foreach (string theme in new[] { "ThemeLight", "ThemeDark" })
        {
            BastionApp app = OpenSettings(context);
            app.ClickId(theme);
            app.Navigate("NavTweaks");
            AutomationElement button = app.Find("TweaksRecommended", PageWait);
            app.Settle();
            using Bitmap picture = Pixels.Capture(button);
            (Color background, Color text, double ratio) = Pixels.TextContrast(picture);
            string result = $"{theme}: {Pixels.Hex(text)} on {Pixels.Hex(background)} = {ratio:0.0}:1";
            results.Add(result);
            context.Check(ratio >= MinimumTextContrast, $"The accent button's text is hard to read. {result}; at least {MinimumTextContrast}:1 is needed.");
            context.Pass(result);
        }

        BastionApp last = OpenSettings(context);
        last.ClickId("ThemeSystem");
        context.CloseApp();
        context.Log.Write($"accent colour as Windows has it: {RegistryProbe.Show(RegistryProbe.Read(RegistryHive.CurrentUser, @"Software\Microsoft\Windows\DWM", "AccentColor"))}");
        return Task.CompletedTask;
    }

    /// <summary>
    /// The Setup area installs Bastion with the setup program and leaves it installed; when it
    /// did not run, the Settings card is checked on a PC without Bastion installed and the
    /// setup program installs it silently. Either way the installed copy must say so.
    /// </summary>
    private static Task Install(StepContext context)
    {
        if (!BastionInstall.IsInstalled())
        {
            SetupFiles? files = SetupFiles.Find(context.Paths);

            if (files == null)
                context.Skip("Bastion is not installed, and the run has no setup programs to install it with (-Setup).");

            BastionApp app = OpenSettings(context);
            app.FindText(context.Text("Settings_InstallTitle"), PageWait);
            context.Check(app.HasText(context.Text("Settings_InstallDetail")) && app.TryFind("SettingsReleasePage") != null, "The Settings card does not send a person to the setup program.");
            context.Check(!app.Find("SettingsScanAtSignIn").IsEnabled, "Scan when I sign in can be turned on from a copy that is not installed.");
            context.CloseApp();
            SetupSteps.InstallSilently(context, files!.Current);
        }

        BastionApp installed = OpenSettings(context, BastionInstall.AppExe());
        installed.FindText(context.Text("Settings_InstalledTitle"), PageWait);
        context.Check(installed.HasText(context.Text("Settings_InstalledDetail", BastionInstall.Folder())), "The Settings card does not say where Bastion is installed.");
        context.Check(File.Exists(BastionInstall.AppExe()) && File.Exists(BastionInstall.AgentExe()) && File.Exists(BastionInstall.BackgroundExe()), $"BastionTweaker.exe, Bastion.Agent.exe or Bastion.Background.exe is missing from {BastionInstall.Folder()}.");
        string? uninstall = RegistryProbe.Read(RegistryHive.LocalMachine, BastionInstall.UninstallKey, "UninstallString") as string;
        context.Check(uninstall != null && uninstall.Contains(BastionInstall.Uninstaller(), StringComparison.OrdinalIgnoreCase), $"The Installed apps entry has the wrong uninstaller: {uninstall ?? "(none)"}");
        context.Check(File.Exists(BastionInstall.Shortcut()), $"There is no Start menu shortcut at {BastionInstall.Shortcut()}.");
        CheckOnlyAdministratorsWrite(context, BastionInstall.Folder());
        CheckOnlyAdministratorsWrite(context, BastionInstall.AgentExe());
        context.Pass($"installed in {BastionInstall.Folder()}");
        context.CloseApp();
        return Task.CompletedTask;
    }

    /// <summary>
    /// No account other than administrators, SYSTEM and TrustedInstaller may change it.
    /// </summary>
    private static void CheckOnlyAdministratorsWrite(StepContext context, string path)
    {
        IReadOnlyList<string> writers = AccessList.OtherWriters(path);
        context.Check(writers.Count == 0, $"Accounts other than administrators can change {path}: {string.Join(", ", writers)}.");
        context.Pass($"only administrators can change {path}");
    }

    private static Task ScansOn(StepContext context)
    {
        if (!BastionInstall.IsInstalled())
            context.Skip("Bastion is not installed; the install step failed or did not run.");

        BastionApp app = OpenSettings(context, BastionInstall.AppExe());

        foreach (string toggle in new[] { "SettingsScanAtSignIn", "SettingsScanWeekly", "SettingsCleanSafeItems" })
        {
            AutomationElement element = app.Find(toggle, PageWait);
            context.Check(element.IsEnabled, $"{toggle} cannot be changed from the installed copy.");
            app.SetToggle(element, true);
            app.Settle();
        }

        context.Check(!app.HasText(context.Text("Settings_AutoScanFailed")), "Bastion says Windows did not let it change the automatic scans.");
        CheckTask(context, BastionInstall.SignInTask, "<LogonTrigger>", "<Delay>PT1M</Delay>", "<Arguments>sign-in</Arguments>");
        CheckTask(context, BastionInstall.WeeklyTask, "<DaysOfWeek><Sunday />", "T10:00:00", "<StartWhenAvailable>true</StartWhenAvailable>", "<Arguments>weekly</Arguments>");
        string settings = BastionInstall.ReadDataFile("app.json");
        context.Check(settings.Contains("\"scanAtSignIn\": true", StringComparison.Ordinal) || settings.Contains("\"scanAtSignIn\":true", StringComparison.Ordinal), $"The choices were not saved: {settings}");
        context.CloseApp();

        context.Set(SignInMarkKey, DateTime.UtcNow.ToString("o", CultureInfo.InvariantCulture));
        return Task.CompletedTask;
    }

    private static void CheckTask(StepContext context, string taskPath, params string[] expected)
    {
        context.Check(TaskProbe.Exists(taskPath), $"The task {taskPath} was not created.");
        string xml = TaskProbe.Xml(taskPath);
        // Task Scheduler indents its XML; the parts are compared without the space between tags.
        string compact = Regex.Replace(xml, @">\s+<", "><");

        foreach (string part in expected)
            context.Check(compact.Contains(part, StringComparison.Ordinal) || xml.Contains(part, StringComparison.Ordinal), $"The task {taskPath} does not have {part}.");

        context.Check(xml.Contains(BastionInstall.BackgroundExe(), StringComparison.OrdinalIgnoreCase), $"The task {taskPath} does not start the installed Bastion.Background.exe.");
        context.Check(xml.Contains("<RunLevel>HighestAvailable</RunLevel>", StringComparison.Ordinal), $"The task {taskPath} does not run with highest privileges.");
        context.Pass($"{taskPath} is set up");
    }

    private static DateTime SummaryTime()
    {
        string? path = BastionInstall.DataFile("last.json");
        return path == null ? DateTime.MinValue : File.GetLastWriteTimeUtc(path);
    }

    private static Task ScanAtSignIn(StepContext context)
    {
        string? mark = context.TryGet(SignInMarkKey);

        if (mark == null)
            context.Skip("The automatic scans were not turned on.");

        DateTime since = DateTime.Parse(mark!, CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind);

        // The runner starts within the minute the task waits after sign-in, so the watch sees
        // the whole scan and its notification.
        using (ConsoleWatch watch = new ConsoleWatch())
        {
            context.Eventually(() => SummaryTime() > since, TaskRunLimit - TimeSpan.FromMinutes(3), "the sign-in scan to finish (it starts a minute after sign-in)");
            string summary = BastionInstall.ReadDataFile("last.json");
            context.Check(summary.Contains("ignIn", StringComparison.Ordinal), $"The last scan was not the sign-in scan: {summary}");
            context.Pass($"the sign-in scan ran: {summary.ReplaceLineEndings(" ")}");
            ExpectNotification(context);
            context.Check(watch.Seen().Count == 0, $"A console window appeared during the sign-in scan or its notification: {string.Join(", ", watch.Seen())}");
            context.Pass("no console window appeared during the sign-in scan and its notification");
        }

        return Task.CompletedTask;
    }

    /// <summary>
    /// Opens the notification centre with Windows+N and looks for Bastion's notification. A
    /// notification can take a moment to reach the centre, and the shell can miss the keys
    /// just after signing in, so like a person it closes the centre and looks again.
    /// </summary>
    private static void ExpectNotification(StepContext context)
    {
        string toast = ExpectNotification(context, text => text.Contains("Bastion ", StringComparison.Ordinal), "Bastion's notification");
        context.Pass($"notification: {toast}");
    }

    /// <summary>
    /// Opens the notification centre and waits for a notification whose text matches,
    /// returning that text. Several notifications from one program can be stacked in the
    /// centre with only the newest one readable, so Windows' own list of what is in the centre
    /// is read as well, and the step says which of the two showed it.
    /// </summary>
    public static string ExpectNotification(StepContext context, Func<string, bool> match, string what)
    {
        using FlaUI.UIA3.UIA3Automation automation = new FlaUI.UIA3.UIA3Automation();
        string? toast = null;
        DateTime deadline = DateTime.UtcNow + NotificationLimit;

        while (toast == null && DateTime.UtcNow < deadline)
        {
            context.Note("open the notification centre");
            Keyboard.TypeSimultaneously(VirtualKeyShort.LWIN, VirtualKeyShort.KEY_N);
            context.Pace.Read();
            DateTime lookUntil = DateTime.UtcNow + NotificationLook;

            while (toast == null && DateTime.UtcNow < lookUntil)
            {
                toast = FindToast(automation, match);

                if (toast != null)
                {
                    context.Note("seen in the notification centre");
                }
                else
                {
                    toast = HistoryTexts().FirstOrDefault(match);

                    if (toast != null)
                        context.Note("in Windows' list of the notification centre's notifications (the centre stacks them)");
                }

                Thread.Sleep(500);
            }

            context.Pace.Read();
            Keyboard.Press(VirtualKeyShort.ESCAPE);
            Thread.Sleep(500);
        }

        context.Check(toast != null, $"{what} is not in the notification centre after {NotificationLimit.TotalSeconds:0} s. {NotificationState()}. Their texts: {string.Join(" | ", HistoryTexts())}");
        return toast!;
    }

    /// <summary>
    /// The text of each of Bastion's notifications that Windows keeps in the notification
    /// centre, read from Windows' own list rather than from the screen.
    /// </summary>
    public static IReadOnlyList<string> HistoryTexts()
    {
        try
        {
            IReadOnlyList<Windows.UI.Notifications.ToastNotification> history = Windows.UI.Notifications.ToastNotificationManager.History.GetHistory(BastionAppId);
            return history.Select(toast => string.Join(" ", toast.Content.GetElementsByTagName("text").Select(node => node.InnerText))).ToList();
        }
        catch (Exception exception) when (exception is COMException or ArgumentException or UnauthorizedAccessException)
        {
            return [];
        }
    }

    /// <summary>
    /// What Windows says about Bastion's notifications: whether they are allowed, and how many
    /// of them are in the notification centre. The id is the one Bastion's installer registers.
    /// </summary>
    public static string NotificationState()
    {
        try
        {
            Windows.UI.Notifications.ToastNotifier notifier = Windows.UI.Notifications.ToastNotificationManager.CreateToastNotifier(BastionAppId);
            int count = Windows.UI.Notifications.ToastNotificationManager.History.GetHistory(BastionAppId).Count;
            return $"Windows says Bastion's notifications are {notifier.Setting}, and {count} of them are in the centre";
        }
        catch (Exception exception) when (exception is COMException or ArgumentException or UnauthorizedAccessException)
        {
            return $"Windows could not say whether Bastion's notifications are allowed: {exception.Message}";
        }
    }

    /// <summary>
    /// Clears Bastion's earlier notifications from the centre, so the ones a step waits for are
    /// not folded into a group of older ones.
    /// </summary>
    public static void ClearNotifications(StepContext context)
    {
        try
        {
            Windows.UI.Notifications.ToastNotificationManager.History.Clear(BastionAppId);
            context.Note("Bastion's earlier notifications are cleared from the notification centre");
        }
        catch (Exception exception) when (exception is COMException or ArgumentException or UnauthorizedAccessException)
        {
            context.Note($"Bastion's earlier notifications could not be cleared: {exception.Message}");
        }
    }

    /// <summary>
    /// The text of Bastion's notification while the centre is open. The centre can close or
    /// redraw while it is read, which is the same as not seeing it yet.
    /// </summary>
    private static string? FindToast(FlaUI.UIA3.UIA3Automation automation, Func<string, bool> match)
    {
        try
        {
            foreach (AutomationElement window in automation.GetDesktop().FindAllChildren())
            {
                string name = window.Properties.Name.ValueOrDefault ?? string.Empty;

                if (!name.Contains("Notification", StringComparison.OrdinalIgnoreCase))
                    continue;

                string? found = window.FindAllDescendants().Select(element => element.Properties.Name.ValueOrDefault ?? string.Empty).FirstOrDefault(match);

                if (found != null)
                    return found;
            }
        }
        catch (COMException)
        {
            return null;
        }

        return null;
    }

    private static Task ScanWeekly(StepContext context)
    {
        if (!TaskProbe.Exists(BastionInstall.WeeklyTask))
            context.Skip("The weekly task was not created.");

        string old = Path.Join(Path.GetTempPath(), "BastionE2E-weekly-old.bin");
        Seed.File(old, 12, DateTime.UtcNow - TimeSpan.FromDays(3));
        DateTime before = SummaryTime();

        context.Note("run the weekly task now");
        using (ConsoleWatch watch = new ConsoleWatch())
        {
            TaskProbe.Run(BastionInstall.WeeklyTask);
            context.Eventually(() => SummaryTime() > before, TaskRunLimit - TimeSpan.FromMinutes(3), "the weekly scan to finish");
            // The notification is started after the summary is written; give it time to show.
            Thread.Sleep(TimeSpan.FromSeconds(5));
            context.Check(watch.Seen().Count == 0, $"A console window appeared during the weekly scan or its notification: {string.Join(", ", watch.Seen())}");
        }

        string summary = BastionInstall.ReadDataFile("last.json");
        context.Check(summary.Contains("eekly", StringComparison.Ordinal), $"The last scan was not the weekly scan: {summary}");
        context.Check(summary.Contains("\"cleaned\": true", StringComparison.Ordinal) || summary.Contains("\"cleaned\":true", StringComparison.Ordinal), $"The weekly scan did not clean: {summary}");
        context.Check(!File.Exists(old), $"{old} is still there after the automatic clean.");
        context.Pass("the weekly scan cleaned the old temporary file");
        return Task.CompletedTask;
    }

    private static Task ScansOff(StepContext context)
    {
        if (!BastionInstall.IsInstalled())
            context.Skip("Bastion is not installed.");

        BastionApp app = OpenSettings(context, BastionInstall.AppExe());

        foreach (string toggle in new[] { "SettingsCleanSafeItems", "SettingsScanWeekly", "SettingsScanAtSignIn" })
        {
            app.SetToggle(app.Find(toggle, PageWait), false);
            app.Settle();
        }

        context.Eventually(() => !TaskProbe.Exists(BastionInstall.SignInTask) && !TaskProbe.Exists(BastionInstall.WeeklyTask), PageWait, "both tasks to be removed");
        context.CloseApp();
        return Task.CompletedTask;
    }

    private static Task Uninstall(StepContext context)
    {
        if (!BastionInstall.IsInstalled())
            context.Skip("Bastion is not installed.");

        context.CloseApp();
        SetupSteps.UninstallLikeAPerson(context, false);
        return Task.CompletedTask;
    }
    #endregion
}
