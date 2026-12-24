using System.Diagnostics;
using System.Globalization;
using System.ServiceProcess;
using Bastion.EndToEnd.Enums;
using Bastion.EndToEnd.Machine;
using Bastion.EndToEnd.Running;
using Bastion.EndToEnd.Ui;
using FlaUI.Core.AutomationElements;

namespace Bastion.EndToEnd.Areas;

/// <summary>
/// Locked files, with real holders: an app with a window, a background process and a
/// Windows service, each holding a file with no sharing. Each is closed, ended or stopped
/// from the page, the file is then moved to the Recycle Bin or deleted permanently, and
/// the machine shows it. A free file must be reported within two seconds. Paths Bastion
/// leaves alone must be refused with their reason. Moving a file the user may not touch
/// to the Recycle Bin must offer "Delete permanently". "Delete at next restart" is checked
/// across a real restart, from the installed copy, with sign-in scans off.
/// </summary>
public static class LockedFileSteps
{
    #region Constants
    public const string Area = "Locked files";
    public const string AppFileName = "held-by-app.txt";
    public const string ProcessFileName = "held-by-process.txt";
    public const string ServiceFileName = "held-by-service.txt";
    public const string RestartFileName = "delete-at-restart.txt";
    private const string HolderService = "BastionE2EHolder";
    private const string HolderServiceName = "Bastion E2E Holder";
    private const string WindowTitle = "Bastion E2E Holder";
    private const string RestartFileKey = "locked.restart.file";
    private static readonly TimeSpan CheckWait = TimeSpan.FromSeconds(30);
    private static readonly TimeSpan FreeLimit = TimeSpan.FromSeconds(2);
    private static readonly TimeSpan ActionWait = TimeSpan.FromSeconds(30);
    private static readonly TimeSpan SignInDeleteWait = TimeSpan.FromMinutes(6);
    #endregion

    #region Static Methods
    public static IReadOnlyList<E2EStep> Create()
    {
        return
        [
            new E2EStep("locked-free", Area, "A file nothing holds is reported free within two seconds", FreeFile),
            new E2EStep("locked-app", Area, "An app holding a file: Close app frees it, Move to Recycle Bin moves it", HeldByApp),
            new E2EStep("locked-process", Area, "A background process: End process frees the file, Delete permanently deletes it", HeldByProcess),
            new E2EStep("locked-service", Area, "A service: Stop service stops it through Windows and frees the file", HeldByService),
            new E2EStep("locked-no-rights", Area, "A file the user may not move offers Delete permanently instead", NoRecycleRights),
            new E2EStep("locked-refusals", Area, "Windows, Program Files, protected folders, drive roots and missing paths are refused", Refusals),
            new E2EStep("locked-restart", Area, "Delete at next restart, from the installed copy with sign-in scans off", DeleteAtRestart) { Break = StepBreak.Restart },
            new E2EStep("locked-restart-after", Area, "After the restart and sign-in the file is gone and the extra task removed", AfterRestart),
        ];
    }

    public static string File(StepContext context, string name)
    {
        return context.Paths.WorkPath(Path.Join("locked", name));
    }

    private static BastionApp Open(StepContext context, string? exe = null)
    {
        BastionApp app = exe == null ? context.StartApp() : context.StartAppFrom(exe);
        app.Navigate("NavUnlock");
        app.Find("LockedPath");
        return app;
    }

    private static void Choose(StepContext context, BastionApp app, string path)
    {
        context.Note($"check {path}");
        app.Type(app.Find("LockedPath"), path);
        app.PressEnter();
    }

    /// <summary>
    /// The button of the holder row that shows this process id.
    /// </summary>
    private static AutomationElement HolderButton(StepContext context, BastionApp app, string buttonId, int processId)
    {
        string process = context.Text("Unlock_Process", processId);

        return app.WaitFor(() =>
        {
            foreach (AutomationElement button in app.Window.FindAllDescendants(condition => condition.ByAutomationId(buttonId)))
            {
                AutomationElement? row = button.Parent;

                for (int level = 0; level < 4 && row != null; level++, row = row.Parent)
                {
                    if (app.Texts(row).Contains(process))
                        return button;
                }
            }

            return null;
        }, CheckWait, $"the {buttonId} button of the row for {process}");
    }

    private static IReadOnlyList<string> RowTexts(BastionApp app, AutomationElement button)
    {
        AutomationElement? row = button.Parent;

        for (int level = 0; level < 3 && row != null; level++)
            row = row.Parent;

        return row == null ? [] : app.Texts(row);
    }

    private static void ExpectFree(StepContext context, BastionApp app, string path)
    {
        app.Find("LockedNothingHolding", CheckWait);
        context.Check(!Fixtures.IsHeld(path), $"The page says nothing holds {path}, but it is still held.");
        context.Pass($"{Path.GetFileName(path)} is reported free");
    }

    private static Task FreeFile(StepContext context)
    {
        string path = File(context, "free.txt");
        Seed.Text(path, "nothing holds this file");
        Seed.GiveToUser(Path.GetDirectoryName(path)!);
        BastionApp app = Open(context);

        // Bastion checks the path when Enter is pressed, so the clock starts there. Finding
        // the box and typing at the runner's watching pace are the test's time, not Bastion's;
        // the runner's pause before the key press still counts against the limit.
        context.Note($"check {path}");
        app.Type(app.Find("LockedPath"), path);
        Stopwatch watch = Stopwatch.StartNew();
        app.PressEnter();
        app.Find("LockedNothingHolding", CheckWait);
        watch.Stop();
        context.Check(watch.Elapsed <= FreeLimit + TimeSpan.FromSeconds(1), $"Reporting a free file took {watch.Elapsed.TotalSeconds:0.0} s; the limit is {FreeLimit.TotalSeconds:0} s.");
        context.Pass($"free file reported {watch.Elapsed.TotalSeconds:0.0} s after Enter");
        context.Check(app.HasText(context.Text("Unlock_NothingHoldingFile")), "The page does not say nothing is holding the file.");
        context.CloseApp();
        Seed.Remove(path);
        return Task.CompletedTask;
    }

    private static Task HeldByApp(StepContext context)
    {
        string path = File(context, AppFileName);
        Seed.Text(path, "held by an app with a window");
        Seed.GiveToUser(Path.GetDirectoryName(path)!);
        Process holder = Fixtures.Hold(context.Paths, path, WindowTitle);

        try
        {
            BastionApp app = Open(context);
            Choose(context, app, path);
            AutomationElement close = HolderButton(context, app, "HolderCloseApp", holder.Id);
            IReadOnlyList<string> row = RowTexts(app, close);
            context.Check(row.Contains(context.Text("Unlock_KindApp")), $"The holder is not shown as an app: {string.Join(" | ", row)}");
            context.Check(app.HasText(context.Text("Unlock_AppsHoldingFile_One")), "The page does not say 1 app is holding this file.");
            context.Check(app.TryFind("LockedMoveToRecycleBin") != null && !app.Find("LockedMoveToRecycleBin").IsEnabled, "Move to Recycle Bin is offered while the file is held.");

            context.Note("Close app");
            app.Click(close);
            context.Eventually(() => holder.HasExited, ActionWait, "the app to close");
            ExpectFree(context, app, path);

            context.Note("Move to Recycle Bin");
            app.ClickId("LockedMoveToRecycleBin");
            app.FindText(context.Text("Unlock_Recycled", AppFileName), ActionWait);
            context.Check(!System.IO.File.Exists(path), $"{path} is still there.");
            context.Check(RecycleBin.Holds(path), $"{path} is not in the user's Recycle Bin.");
            context.Pass("the file is in the user's Recycle Bin");
        }
        finally
        {
            Fixtures.Stop(holder);
        }

        context.CloseApp();
        return Task.CompletedTask;
    }

    private static Task HeldByProcess(StepContext context)
    {
        string path = File(context, ProcessFileName);
        Seed.Text(path, "held by a background process");
        Seed.GiveToUser(Path.GetDirectoryName(path)!);
        Process holder = Fixtures.Hold(context.Paths, path);

        try
        {
            BastionApp app = Open(context);
            Choose(context, app, path);
            AutomationElement end = HolderButton(context, app, "HolderEndProcess", holder.Id);
            IReadOnlyList<string> row = RowTexts(app, end);
            context.Check(row.Contains(context.Text("Unlock_KindBackgroundProcess")), $"The holder is not shown as a background process: {string.Join(" | ", row)}");

            context.Note("End process: Cancel first");
            app.Click(end);
            AppDialog dialog = app.WaitForDialog();
            context.Check(dialog.Shows(context.Strings.Start("Unlock_EndTitle")), $"The end confirmation has the wrong title: {string.Join(" | ", dialog.Texts)}");
            dialog.Cancel();
            context.Check(!holder.HasExited, "Cancel ended the process anyway.");

            context.Note("End process: confirm");
            app.Click(HolderButton(context, app, "HolderEndProcess", holder.Id));
            app.WaitForDialog().Confirm();
            context.Eventually(() => holder.HasExited, ActionWait, "the process to end");
            ExpectFree(context, app, path);

            context.Note("Delete permanently");
            app.ClickId("LockedDeletePermanently");
            dialog = app.WaitForDialog();
            context.Check(dialog.Shows(context.Text("Unlock_DeleteConfirmTitle", ProcessFileName)), $"The delete confirmation has the wrong title: {string.Join(" | ", dialog.Texts)}");
            dialog.Confirm();
            app.FindText(context.Text("Unlock_Deleted", ProcessFileName), ActionWait);
            context.Check(!System.IO.File.Exists(path), $"{path} is still there.");
            context.Check(!RecycleBin.Holds(path), $"{path} went to the Recycle Bin although it was deleted permanently.");
            context.Pass("the file is deleted for good");
        }
        finally
        {
            Fixtures.Stop(holder);
        }

        context.CloseApp();
        return Task.CompletedTask;
    }

    private static Task HeldByService(StepContext context)
    {
        string path = File(context, ServiceFileName);
        Seed.Text(path, "held by a service");

        if (ServiceProbe.Exists(HolderService))
            ServiceProbe.Remove(HolderService);

        ServiceProbe.Install(HolderService, HolderServiceName, Fixtures.CommandLine(context.Paths, "service", "--name", HolderService, "--hold", path), "demand", null);

        try
        {
            ServiceProbe.Start(HolderService);
            ServiceProbe.WaitForStatus(HolderService, ServiceControllerStatus.Running);
            context.Eventually(() => Fixtures.IsHeld(path), ActionWait, "the service to hold the file");
            int processId = ServiceProcessId(HolderService);

            BastionApp app = Open(context);
            Choose(context, app, path);
            AutomationElement stop = HolderButton(context, app, "HolderStopService", processId);
            IReadOnlyList<string> row = RowTexts(app, stop);
            context.Check(row.Contains(context.Text("Unlock_KindService")) && row.Contains(HolderService), $"The holder is not shown as the service {HolderService}: {string.Join(" | ", row)}");
            context.Check(app.TryFind("HolderEndProcess") == null, "End process is offered for a service; services are only stopped.");

            context.Note("Stop service");
            app.Click(stop);
            AppDialog dialog = app.WaitForDialog();
            context.Check(dialog.Shows(context.Strings.Start("Unlock_StopTitle")), $"The stop confirmation has the wrong title: {string.Join(" | ", dialog.Texts)}");
            dialog.Confirm();
            context.Eventually(() => ServiceProbe.Status(HolderService) == ServiceControllerStatus.Stopped, ActionWait, "the service to stop");
            ExpectFree(context, app, path);
        }
        finally
        {
            ServiceProbe.Remove(HolderService);
        }

        Seed.Remove(path);
        context.CloseApp();
        return Task.CompletedTask;
    }

    private static int ServiceProcessId(string name)
    {
        string output = Shell.Require("sc.exe", "queryex", name);
        string line = output.Split('\n').First(text => text.Trim().StartsWith("PID", StringComparison.Ordinal));
        return int.Parse(line.Split(':')[1].Trim(), CultureInfo.InvariantCulture);
    }

    /// <summary>
    /// The move runs as the signed-in user without administrator rights; a file only
    /// administrators may change cannot go to their Recycle Bin, and the page must say so
    /// and leave "Delete permanently", which runs elevated.
    /// </summary>
    private static Task NoRecycleRights(StepContext context)
    {
        const string name = "administrators-only.txt";
        string path = File(context, name);
        Seed.Text(path, "only administrators may change this file");
        Shell.Require("icacls.exe", path, "/inheritance:r", "/grant:r", "*S-1-5-32-544:F", "*S-1-5-18:F");

        BastionApp app = Open(context);
        Choose(context, app, path);
        app.Find("LockedNothingHolding", CheckWait);
        context.Note("Move to Recycle Bin");
        app.ClickId("LockedMoveToRecycleBin");
        app.FindText(context.Text("Unlock_NoRecycleRights", name), ActionWait);
        context.Check(System.IO.File.Exists(path), $"{path} is gone although the page said it could not be moved.");
        context.Pass("the page says the file cannot go to the Recycle Bin");

        context.Note("Delete permanently");
        app.ClickId("LockedDeletePermanently");
        app.WaitForDialog().Confirm();
        app.FindText(context.Text("Unlock_Deleted", name), ActionWait);
        context.Check(!System.IO.File.Exists(path), $"{path} is still there after Delete permanently.");
        context.CloseApp();
        return Task.CompletedTask;
    }

    private static Task Refusals(StepContext context)
    {
        string windowsFile = Path.Join(Environment.GetFolderPath(Environment.SpecialFolder.System), @"drivers\etc\hosts");
        string programFolder = Path.Join(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), "BastionE2E-Refusal");
        string programFile = Path.Join(programFolder, "data.txt");
        string protectedFile = Path.Join(Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData), @"Package Cache\BastionE2E-Refusal\keep.bin");
        string missing = File(context, "not-there.txt");
        Seed.Text(programFile, "inside Program Files");
        Seed.Text(protectedFile, "inside a protected folder");

        (string Path, string TitleKey, string ReasonKey)[] cases =
        [
            (windowsFile, "Unlock_RefusedTitle", "Unlock_RefusedWindowsFolder"),
            (programFile, "Unlock_RefusedTitle", "Unlock_RefusedProgramFiles"),
            (programFolder, "Unlock_RefusedTitleFolder", "Unlock_RefusedProgramFiles"),
            (protectedFile, "Unlock_RefusedTitle", "Unlock_RefusedProtectedFolder"),
            (Path.GetPathRoot(windowsFile)!, "Unlock_RefusedTitleFolder", "Unlock_RefusedDriveRoot"),
            (missing, "Unlock_NotFoundTitle", "Unlock_RefusedNotFound"),
        ];

        BastionApp app = Open(context);

        foreach ((string path, string titleKey, string reasonKey) in cases)
        {
            Choose(context, app, path);
            string title = context.Text(titleKey);
            string reason = context.Strings.Start(reasonKey);
            app.WaitUntil(() => app.HasText(title) && app.Texts().Any(text => text.StartsWith(reason, StringComparison.Ordinal)), CheckWait, $"'{title}' with '{reason}…' for {path}");
            context.Check(app.TryFind("LockedMoveToRecycleBin") == null, $"Deleting is offered for {path}.");
            context.Pass($"{path}: {title}");
        }

        context.Check(System.IO.File.Exists(windowsFile) && System.IO.File.Exists(programFile) && System.IO.File.Exists(protectedFile), "A refused file was changed.");
        Seed.Remove(programFolder);
        Seed.Remove(Path.GetDirectoryName(protectedFile)!);
        context.CloseApp();
        return Task.CompletedTask;
    }

    private static Task DeleteAtRestart(StepContext context)
    {
        if (!BastionInstall.IsInstalled())
            context.Skip("Bastion is not installed for all users, which Delete at next restart needs; the Settings steps install it.");

        context.Check(!TaskProbe.Exists(BastionInstall.SignInTask), "The sign-in task is there before the test; sign-in scans should be off.");
        string path = File(context, RestartFileName);
        Seed.Text(path, "delete me at the next restart");
        Seed.GiveToUser(Path.GetDirectoryName(path)!);
        Process holder = Fixtures.Hold(context.Paths, path);
        context.Set(RestartFileKey, path);

        try
        {
            BastionApp app = Open(context, BastionInstall.AppExe());
            Choose(context, app, path);
            HolderButton(context, app, "HolderEndProcess", holder.Id);
            context.Check(app.Find("LockedDeleteAtRestart").IsEnabled, "Delete at next restart is not offered from the installed copy.");
            context.Note("Delete at next restart");
            app.ClickId("LockedDeleteAtRestart");
            AppDialog dialog = app.WaitForDialog();
            context.Check(dialog.Shows(context.Text("Unlock_RestartConfirmTitle", RestartFileName)), $"The confirmation has the wrong title: {string.Join(" | ", dialog.Texts)}");
            dialog.Confirm();
            app.FindText(context.Text("Unlock_Scheduled", RestartFileName), ActionWait);
            context.Check(TaskProbe.Exists(BastionInstall.SignInTask), "No sign-in task was created to delete the file at the next sign-in.");
            context.Pass("queued, and the sign-in task is there");
        }
        finally
        {
            context.CloseApp();
        }

        // The holder keeps it until Windows restarts.
        return Task.CompletedTask;
    }

    private static Task AfterRestart(StepContext context)
    {
        string? path = context.TryGet(RestartFileKey);

        if (path == null)
            context.Skip("Nothing was queued for deletion at the restart.");

        context.Eventually(() => !System.IO.File.Exists(path!), SignInDeleteWait, $"{Path.GetFileName(path)} to be deleted after the sign-in");
        context.Eventually(() => !TaskProbe.Exists(BastionInstall.SignInTask), TimeSpan.FromMinutes(2), "the sign-in task, there only for the delete, to be removed");
        return Task.CompletedTask;
    }
    #endregion
}
