using System.Security;
using System.Security.Principal;
using System.Text;
using Bastion.EndToEnd.Enums;
using Bastion.EndToEnd.Machine;
using Bastion.EndToEnd.Running;
using Bastion.EndToEnd.Ui;
using Microsoft.Win32;

namespace Bastion.EndToEnd.Areas;

/// <summary>
/// Startup, with one test entry of every kind Bastion lists. Each runs the fixture
/// "marker", which adds a line to its own file, so whether it ran is read from the disk:
/// - turned off in the window: Task Manager's StartupApproved value says off, or the task
///   is disabled; after a real sign-out and sign-in, and after a real restart, no marker;
/// - turned on again: the value says on, the task is enabled, and after a restart every
///   entry writes its marker.
/// </summary>
public static class StartupSteps
{
    #region Constants
    public const string Area = "Startup";
    private const string Label = "e2e-startup-";
    private const string TaskFolder = @"\BastionE2E-Startup\";
    private const string ApprovedRun = @"Software\Microsoft\Windows\CurrentVersion\Explorer\StartupApproved\Run";
    private const string ApprovedRun32 = @"Software\Microsoft\Windows\CurrentVersion\Explorer\StartupApproved\Run32";
    private const string ApprovedFolder = @"Software\Microsoft\Windows\CurrentVersion\Explorer\StartupApproved\StartupFolder";
    private const string RunKey = @"Software\Microsoft\Windows\CurrentVersion\Run";
    private const string Run32Key = @"Software\WOW6432Node\Microsoft\Windows\CurrentVersion\Run";
    private static readonly TimeSpan QuietWait = TimeSpan.FromSeconds(75);
    private static readonly TimeSpan RunWait = TimeSpan.FromMinutes(3);
    #endregion

    #region Static Fields
    private static readonly TestEntry[] entries =
    [
        new TestEntry("user-run", StartupEntryKind.UserRun, "RegistryCurrentUser:BastionE2E-UserRun"),
        new TestEntry("machine-run", StartupEntryKind.MachineRun, "RegistryAllUsers:BastionE2E-MachineRun"),
        new TestEntry("machine-run32", StartupEntryKind.MachineRun32, "RegistryAllUsers32:BastionE2E-MachineRun32"),
        new TestEntry("user-folder", StartupEntryKind.UserFolder, "StartupFolderCurrentUser:BastionE2E-UserFolder.lnk"),
        new TestEntry("all-folder", StartupEntryKind.AllUsersFolder, "StartupFolderAllUsers:BastionE2E-AllFolder.lnk"),
        new TestEntry("sign-in-task", StartupEntryKind.SignInTask, $"ScheduledTask:{TaskFolder}SignIn"),
        new TestEntry("background-task", StartupEntryKind.BackgroundTask, $"BackgroundTask:{TaskFolder}Background"),
    ];
    #endregion

    #region Static Methods
    public static IReadOnlyList<E2EStep> Create()
    {
        return
        [
            new E2EStep("startup-create", Area, "Test entries of every kind are listed and on", CreateEntries),
            new E2EStep("startup-off", Area, "Turning each entry off is written where Windows reads it", TurnAllOff) { Break = StepBreak.SignOut },
            new E2EStep("startup-off-sign-in", Area, "After signing out and in, no entry that is off ran", CheckNoneRanAfterSignIn) { Break = StepBreak.Restart },
            new E2EStep("startup-off-restart", Area, "After a restart, no entry that is off ran", CheckNoneRanAfterRestart),
            new E2EStep("startup-on", Area, "Turning each entry on again is written where Windows reads it", TurnAllOn) { Break = StepBreak.Restart },
            new E2EStep("startup-on-restart", Area, "After a restart, every entry that is on ran", CheckAllRan),
        ];
    }

    /// <summary>
    /// Removes the test entries; the History steps undo a change to one of them first.
    /// </summary>
    public static IReadOnlyList<E2EStep> CreateCleanup()
    {
        return [new E2EStep("startup-remove", Area, "Removes the test entries", RemoveEntries)];
    }

    public static string EntryId(string label)
    {
        return entries.Single(entry => string.Equals(entry.Label, label, StringComparison.Ordinal)).Id;
    }

    public static string SearchText
    {
        get
        {
            return Label;
        }
    }

    private static string MarkerOf(StepContext context, TestEntry entry)
    {
        return context.Paths.WorkPath($@"startup\{entry.Label}.log");
    }

    private static string FixtureCommand(StepContext context, TestEntry entry)
    {
        return Fixtures.CommandLine(context.Paths, "marker", "--file", MarkerOf(context, entry), "--label", Label + entry.Label);
    }

    private static void ClearMarkers(StepContext context)
    {
        foreach (TestEntry entry in entries)
        {
            if (File.Exists(MarkerOf(context, entry)))
                File.Delete(MarkerOf(context, entry));
        }

        Directory.CreateDirectory(context.Paths.WorkPath("startup"));
    }

    private static Task CreateEntries(StepContext context)
    {
        RemoveAll(context);
        ClearMarkers(context);

        foreach (TestEntry entry in entries)
        {
            context.Note($"create {entry.Label}");
            CreateEntry(context, entry);
        }

        BastionApp app = OpenFiltered(context);

        foreach (TestEntry entry in entries)
        {
            context.Check(app.IsOn(app.Find("StartupToggle", entry.Id, TimeSpan.FromSeconds(30))), $"{entry.Id} is listed but off.");
            context.Pass($"{entry.Label} is listed and on");
        }

        return Task.CompletedTask;
    }

    private static BastionApp OpenFiltered(StepContext context)
    {
        BastionApp app = context.StartApp();
        app.Navigate("NavStartup");
        app.Type(app.Find("StartupSearch", TimeSpan.FromSeconds(30)), Label);
        app.Settle();
        return app;
    }

    private static Task TurnAllOff(StepContext context)
    {
        // Markers from the last sign-in go first, so a step that fails here leaves none
        // behind for the next check to count.
        ClearMarkers(context);
        SetAll(context, false);
        ClearMarkers(context);
        return Task.CompletedTask;
    }

    private static Task TurnAllOn(StepContext context)
    {
        // Markers from the last sign-in go first, so a step that fails here leaves none
        // behind for the next check to count.
        ClearMarkers(context);
        SetAll(context, true);
        ClearMarkers(context);
        return Task.CompletedTask;
    }

    private static void SetAll(StepContext context, bool on)
    {
        BastionApp app = OpenFiltered(context);

        foreach (TestEntry entry in entries)
        {
            context.Note($"turn {entry.Label} {(on ? "on" : "off")}");
            app.SetToggle(app.Find("StartupToggle", entry.Id, TimeSpan.FromSeconds(30)), on);
            context.Eventually(() => IsOnInWindows(entry) == on, TimeSpan.FromSeconds(15), $"Windows to have {entry.Label} {(on ? "on" : "off")}");
        }

        context.CloseApp();

        // Read back by a fresh window, the way the page shows it after a restart.
        app = OpenFiltered(context);

        foreach (TestEntry entry in entries)
            context.Equal(on, app.IsOn(app.Find("StartupToggle", entry.Id, TimeSpan.FromSeconds(30))), $"{entry.Label} shown on after reopening");

        context.CloseApp();
    }

    private static Task CheckNoneRanAfterSignIn(StepContext context)
    {
        context.Note("waiting to see that nothing starts");
        Thread.Sleep(QuietWait);
        List<string> ran = entries.Where(entry => entry.Kind != StartupEntryKind.BackgroundTask && File.Exists(MarkerOf(context, entry))).Select(entry => entry.Label).ToList();
        ClearMarkers(context);
        context.Check(ran.Count == 0, $"Entries that are off ran after signing in: {string.Join(", ", ran)}.");
        context.Pass("no entry that is off ran after signing in");
        return Task.CompletedTask;
    }

    private static Task CheckNoneRanAfterRestart(StepContext context)
    {
        context.Note("waiting to see that nothing starts");
        Thread.Sleep(QuietWait);
        List<string> ran = entries.Where(entry => File.Exists(MarkerOf(context, entry))).Select(entry => entry.Label).ToList();
        context.Check(ran.Count == 0, $"Entries that are off ran after a restart: {string.Join(", ", ran)}.");
        context.Pass("no entry that is off ran after a restart");
        return Task.CompletedTask;
    }

    private static Task CheckAllRan(StepContext context)
    {
        foreach (TestEntry entry in entries)
        {
            context.Note($"waiting for {entry.Label}");
            context.Eventually(() => File.Exists(MarkerOf(context, entry)), RunWait, $"{entry.Label} to run after the restart");
        }

        return Task.CompletedTask;
    }

    private static Task RemoveEntries(StepContext context)
    {
        RemoveAll(context);

        foreach (TestEntry entry in entries)
            context.Check(!Exists(entry), $"{entry.Label} is still on the machine.");

        context.Pass("the test entries are gone");
        return Task.CompletedTask;
    }

    private static void CreateEntry(StepContext context, TestEntry entry)
    {
        string command = FixtureCommand(context, entry);

        switch (entry.Kind)
        {
            case StartupEntryKind.UserRun:
                RegistryProbe.Write(RegistryHive.CurrentUser, RunKey, entry.Key, command, RegistryValueKind.String);
                break;
            case StartupEntryKind.MachineRun:
                RegistryProbe.Write(RegistryHive.LocalMachine, RunKey, entry.Key, command, RegistryValueKind.String);
                break;
            case StartupEntryKind.MachineRun32:
                RegistryProbe.Write(RegistryHive.LocalMachine, Run32Key, entry.Key, command, RegistryValueKind.String);
                break;
            case StartupEntryKind.UserFolder:
            case StartupEntryKind.AllUsersFolder:
                CreateShortcut(Path.Join(FolderOf(entry), entry.Key), context.Paths.RunnerExe, Fixtures.Arguments("marker", "--file", MarkerOf(context, entry), "--label", Label + entry.Label));
                break;
            case StartupEntryKind.SignInTask:
            case StartupEntryKind.BackgroundTask:
                string xml = context.Paths.WorkPath($@"startup\{entry.Label}.xml");
                File.WriteAllText(xml, TaskXml(context, entry), Encoding.Unicode);
                TaskProbe.CreateFromXml(entry.Key, xml);
                break;
        }

        context.Check(Exists(entry), $"{entry.Label} was not created.");
    }

    private static string FolderOf(TestEntry entry)
    {
        return Environment.GetFolderPath(entry.Kind == StartupEntryKind.UserFolder ? Environment.SpecialFolder.Startup : Environment.SpecialFolder.CommonStartup);
    }

    private static void CreateShortcut(string path, string target, string arguments)
    {
        string script = $"$s = (New-Object -ComObject WScript.Shell).CreateShortcut('{path.Replace("'", "''", StringComparison.Ordinal)}'); $s.TargetPath = '{target.Replace("'", "''", StringComparison.Ordinal)}'; $s.Arguments = '{arguments.Replace("'", "''", StringComparison.Ordinal)}'; $s.Save()";
        Shell.Require("powershell.exe", "-NoProfile", "-Command", script);
    }

    private static string TaskXml(StepContext context, TestEntry entry)
    {
        string user = SecurityElement.Escape(WindowsIdentity.GetCurrent().Name);
        bool signIn = entry.Kind == StartupEntryKind.SignInTask;
        string trigger = signIn ? $"<LogonTrigger><Enabled>true</Enabled><UserId>{user}</UserId></LogonTrigger>" : "<BootTrigger><Enabled>true</Enabled></BootTrigger>";
        string principal = signIn ? $"<UserId>{user}</UserId><LogonType>InteractiveToken</LogonType><RunLevel>LeastPrivilege</RunLevel>" : "<UserId>S-1-5-18</UserId><RunLevel>HighestAvailable</RunLevel>";
        string arguments = SecurityElement.Escape(Fixtures.Arguments("marker", "--file", MarkerOf(context, entry), "--label", Label + entry.Label))!;
        return $"""
            <?xml version="1.0" encoding="UTF-16"?>
            <Task version="1.2" xmlns="http://schemas.microsoft.com/windows/2004/02/mit/task">
              <RegistrationInfo><Description>Bastion end-to-end test entry</Description></RegistrationInfo>
              <Triggers>{trigger}</Triggers>
              <Principals><Principal id="Author">{principal}</Principal></Principals>
              <Settings>
                <MultipleInstancesPolicy>IgnoreNew</MultipleInstancesPolicy>
                <DisallowStartIfOnBatteries>false</DisallowStartIfOnBatteries>
                <StopIfGoingOnBatteries>false</StopIfGoingOnBatteries>
                <ExecutionTimeLimit>PT5M</ExecutionTimeLimit>
                <Enabled>true</Enabled>
              </Settings>
              <Actions Context="Author"><Exec><Command>{SecurityElement.Escape(context.Paths.RunnerExe)}</Command><Arguments>{arguments}</Arguments></Exec></Actions>
            </Task>
            """;
    }

    private static bool Exists(TestEntry entry)
    {
        return entry.Kind switch
        {
            StartupEntryKind.UserRun => RegistryProbe.ValueExists(RegistryHive.CurrentUser, RunKey, entry.Key),
            StartupEntryKind.MachineRun => RegistryProbe.ValueExists(RegistryHive.LocalMachine, RunKey, entry.Key),
            StartupEntryKind.MachineRun32 => RegistryProbe.ValueExists(RegistryHive.LocalMachine, Run32Key, entry.Key),
            StartupEntryKind.UserFolder or StartupEntryKind.AllUsersFolder => File.Exists(Path.Join(FolderOf(entry), entry.Key)),
            _ => TaskProbe.Exists(entry.Key),
        };
    }

    /// <summary>
    /// What Windows itself will go by at the next sign-in: the StartupApproved value
    /// Explorer reads, or the task's own enabled flag.
    /// </summary>
    private static bool IsOnInWindows(TestEntry entry)
    {
        return entry.Kind switch
        {
            StartupEntryKind.UserRun => Approved(RegistryHive.CurrentUser, ApprovedRun, entry.Key),
            StartupEntryKind.MachineRun => Approved(RegistryHive.LocalMachine, ApprovedRun, entry.Key),
            StartupEntryKind.MachineRun32 => Approved(RegistryHive.LocalMachine, ApprovedRun32, entry.Key),
            StartupEntryKind.UserFolder => Approved(RegistryHive.CurrentUser, ApprovedFolder, entry.Key),
            StartupEntryKind.AllUsersFolder => Approved(RegistryHive.LocalMachine, ApprovedFolder, entry.Key),
            _ => TaskProbe.IsEnabled(entry.Key),
        };
    }

    private static bool Approved(RegistryHive hive, string key, string name)
    {
        return RegistryProbe.Read(hive, key, name) is not byte[] value || value.Length == 0 || (value[0] & 1) == 0;
    }

    private static void RemoveAll(StepContext context)
    {
        foreach (TestEntry entry in entries)
        {
            switch (entry.Kind)
            {
                case StartupEntryKind.UserRun:
                    RegistryProbe.DeleteValue(RegistryHive.CurrentUser, RunKey, entry.Key);
                    RegistryProbe.DeleteValue(RegistryHive.CurrentUser, ApprovedRun, entry.Key);
                    break;
                case StartupEntryKind.MachineRun:
                    RegistryProbe.DeleteValue(RegistryHive.LocalMachine, RunKey, entry.Key);
                    RegistryProbe.DeleteValue(RegistryHive.LocalMachine, ApprovedRun, entry.Key);
                    break;
                case StartupEntryKind.MachineRun32:
                    RegistryProbe.DeleteValue(RegistryHive.LocalMachine, Run32Key, entry.Key);
                    RegistryProbe.DeleteValue(RegistryHive.LocalMachine, ApprovedRun32, entry.Key);
                    break;
                case StartupEntryKind.UserFolder:
                    Seed.Remove(Path.Join(FolderOf(entry), entry.Key));
                    RegistryProbe.DeleteValue(RegistryHive.CurrentUser, ApprovedFolder, entry.Key);
                    break;
                case StartupEntryKind.AllUsersFolder:
                    Seed.Remove(Path.Join(FolderOf(entry), entry.Key));
                    RegistryProbe.DeleteValue(RegistryHive.LocalMachine, ApprovedFolder, entry.Key);
                    break;
                default:
                    TaskProbe.Remove(entry.Key);
                    break;
            }
        }

        Shell.Run("schtasks.exe", "/Delete", "/TN", TaskFolder.TrimEnd('\\'), "/F");
        context.Log.Write("test entries removed");
    }
    #endregion

    private sealed record TestEntry(string Label, StartupEntryKind Kind, string Id)
    {
        public string Key
        {
            get
            {
                return Id[(Id.IndexOf(':', StringComparison.Ordinal) + 1)..];
            }
        }
    }
}
