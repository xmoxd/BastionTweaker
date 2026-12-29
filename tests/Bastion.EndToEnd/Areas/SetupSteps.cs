using System.Diagnostics;
using System.Drawing;
using System.Globalization;
using Bastion.EndToEnd.Machine;
using Bastion.EndToEnd.Reporting;
using Bastion.EndToEnd.Running;
using Bastion.EndToEnd.Ui;
using FlaUI.Core.AutomationElements;
using Microsoft.Win32;

namespace Bastion.EndToEnd.Areas;

/// <summary>
/// The setup program, used the way a person and a script use it: the files from the build
/// are checked again before anything runs; the wizard is clicked through with and without a
/// desktop icon, cancelled halfway, and run over itself to repair; an older setup program is
/// refused; the uninstaller is answered both ways and run silently; links open only their
/// page; and Bastion is upgraded over an older setup-installed version, with a game session
/// running and the vault open. The vault and the subscriptions list
/// must come through every one of these unchanged and still open afterwards. The area ends
/// with this commit's Bastion installed, for the steps that need an installed copy.
/// </summary>
public static class SetupSteps
{
    #region Constants
    public const string Area = "Setup";
    private const string ProductName = "Bastion Tweaker";
    private const string Publisher = "xmoxd";
    private const string PersonalKey = "setup.personal";
    private const string DesktopIconOption = "Create a desktop icon";
    private const string StartAppOption = "Start Bastion Tweaker when setup finishes";
    private const string RemoveDataQuestion = "Also remove Bastion's settings and history?";
    private const string CrashFile = "crash.txt";
    private const string UnreadableMarker = ".unreadable-";
    private const int DesktopIconIndex = 0;
    private const int StartAppIndex = 1;
    private const int RefusedExitCode = 1;
    private const int FolderCheckFailedExitCode = 20;
    private static readonly TimeSpan InstallLimit = TimeSpan.FromMinutes(10);
    private static readonly TimeSpan WindowWait = TimeSpan.FromSeconds(60);
    private static readonly TimeSpan StartWait = TimeSpan.FromSeconds(90);
    private static readonly TimeSpan PageWait = TimeSpan.FromSeconds(30);
    private static readonly TimeSpan CloseWait = TimeSpan.FromSeconds(45);
    private static readonly TimeSpan LinkWait = TimeSpan.FromSeconds(25);
    // Started by nothing else in the guest during the step, so any new one counts.
    private static readonly string[] ShellPrograms = ["calc", "CalculatorApp", "notepad", "wscript", "cscript", "mshta"];
    // The run's host reaches the guest through PowerShell Direct, which starts these by
    // itself every few seconds: one counts only when a Bastion from the step started it.
    private static readonly string[] CommandLines = ["cmd", "powershell", "pwsh"];
    private static readonly string[] HostileLinks =
    [
        @"bastion-tweaker:..\..\Windows\System32\cmd.exe",
        @"bastion-tweaker:C:\Windows\System32\calc.exe",
        "bastion-tweaker:startup --sample-data",
        "bastion-tweaker:startup\" --sample-data \"x",
        "bastion-tweaker:-sample-data",
        "bastion-tweaker://startup/../../vault",
        "bastion-tweaker:%2e%2e%2fsettings",
        "bastion-tweaker:startup%00evil",
        "bastion-tweaker:startup&calc",
        "bastion-tweaker:st\u00e4rtup",
        "bastion-tweaker:",
    ];
    #endregion

    #region Static Methods
    public static IReadOnlyList<E2EStep> Create()
    {
        return
        [
            new E2EStep("setup-files", Area, "The setup programs from the build are the files it recorded and say the right version, name and publisher", Fresh(CheckFiles)),
            new E2EStep("setup-not-installed", Area, "With nothing installed, Settings points to the setup program, and a vault and subscription are ready to keep", Fresh(NotInstalled)) { Limit = InstallLimit },
            new E2EStep("setup-cancel", Area, "Cancelling the wizard on its Options page leaves nothing behind", Fresh(Cancel)),
            new E2EStep("setup-wizard", Area, "Clicking through the wizard without a desktop icon installs Bastion for all users and starts it", Fresh(Wizard)) { Limit = InstallLimit },
            new E2EStep("setup-start-menu", Area, "Bastion starts from the Start menu, passes its own check and can turn on automatic scans", Fresh(StartMenu)),
            new E2EStep("setup-links", Area, "A bastion-tweaker: link opens only a page from the fixed list; anything else opens Home and runs nothing", Fresh(Links)) { Limit = TimeSpan.FromMinutes(12) },
            new E2EStep("setup-repair", Area, "Running the same version again, with Bastion and its background program running, repairs the copy and keeps the tasks", Fresh(Repair)) { Limit = InstallLimit },
            new E2EStep("setup-older-refused", Area, "An older setup program refuses, with a plain message, and changes nothing", Fresh(OlderRefused)),
            new E2EStep("setup-uninstall-keep", Area, "The uninstaller, answered No, removes Bastion but keeps its settings, the vault and subscriptions", Fresh(UninstallKeep)) { Limit = InstallLimit },
            new E2EStep("setup-silent", Area, "A silent install with a desktop icon, then a silent uninstall that removes the settings and history", Fresh(Silent)) { Limit = InstallLimit },
            new E2EStep("setup-uninstall-remove", Area, "The vault and subscriptions open after reinstalling; the uninstaller, answered Yes, removes the settings and history only", Fresh(UninstallRemove)) { Limit = InstallLimit + InstallLimit },
            new E2EStep("setup-arm64-refused", Area, "The ARM64 setup program refuses on an x64 PC and changes nothing", Fresh(Arm64Refused)),
            new E2EStep("setup-over-older", Area, "Over an older setup-installed version and its background program, during a game session with the vault open", Fresh(OverOlder)) { Limit = InstallLimit + InstallLimit },
            new E2EStep("setup-downloaded", Area, "A setup program marked as downloaded from the internet: what Windows shows, and it still installs and runs", Fresh(Downloaded)) { Limit = InstallLimit },
        ];
    }

    /// <summary>
    /// A setup or uninstaller window left open by a step that failed would make every later
    /// setup refuse to start ("Setup is currently running"); each step starts without one.
    /// </summary>
    private static Func<StepContext, Task> Fresh(Func<StepContext, Task> step)
    {
        return context =>
        {
            SetupWindows.EndLeftovers(context.Log);
            return step(context);
        };
    }

    /// <summary>
    /// Installs Bastion with the setup program without any window, as a script would.
    /// </summary>
    public static void InstallSilently(StepContext context, string setup, bool desktopIcon = false)
    {
        ShellResult result = RunSilently(context, setup, $"install-{Path.GetFileNameWithoutExtension(setup)}", desktopIcon ? ["/MERGETASKS=desktopicon"] : []);
        context.Check(result.ExitCode == 0, $"{Path.GetFileName(setup)} ended with {result.ExitCode}.");
        context.Check(BastionInstall.IsInstalled(), $"{Path.GetFileName(setup)} finished, but Bastion is not installed.");
        context.Pass($"{Path.GetFileName(setup)} installed Bastion silently");
    }

    /// <summary>
    /// Uninstalls as Installed apps does: the uninstaller's own questions, answered like a
    /// person, with the data question answered as asked.
    /// </summary>
    public static void UninstallLikeAPerson(StepContext context, bool removeData)
    {
        context.Check(File.Exists(BastionInstall.Uninstaller()), $"There is no uninstaller at {BastionInstall.Uninstaller()}.");
        DateTime since = DateTime.Now;
        string log = LogPath(context, removeData ? "uninstall-yes" : "uninstall-no");
        context.Note($"run {BastionInstall.Uninstaller()}");
        using Process uninstaller = Process.Start(new ProcessStartInfo(BastionInstall.Uninstaller(), $"\"/LOG={log}\"") { UseShellExecute = false }) ?? throw new StepFailedException("The uninstaller did not start.");
        using SetupWindows windows = new SetupWindows(context.Pace, context.Log);

        Window sure = windows.Message(text => text.Contains("remove", StringComparison.OrdinalIgnoreCase) && text.Contains(ProductName, StringComparison.Ordinal), WindowWait, "the uninstaller's confirmation");
        context.Log.Write($"uninstaller asks: {string.Join(" | ", SetupWindows.Texts(sure))}");
        windows.Press(sure, "Yes");

        Window question = windows.Message(text => text.StartsWith(RemoveDataQuestion, StringComparison.Ordinal), WindowWait, "the question about Bastion's settings and history");
        string asked = string.Join(" | ", SetupWindows.Texts(question));
        context.Log.Write($"uninstaller asks: {asked}");
        Shot(context, removeData ? "uninstall-question-yes" : "uninstall-question-no");
        context.Check(asked.Contains(BastionInstall.DataFolder(), StringComparison.OrdinalIgnoreCase), $"The question does not say which folder it removes: {asked}");
        context.Check(asked.Contains("never removed", StringComparison.Ordinal) && asked.Contains("%LOCALAPPDATA%", StringComparison.Ordinal), $"The question does not say the vault and subscriptions stay, and where: {asked}");
        RecordTempFolder(context, since, "uninstaller");
        windows.Press(question, removeData ? "Yes" : "No");

        Window done = windows.Message(text => text.Contains("successfully", StringComparison.OrdinalIgnoreCase), InstallLimit, "the uninstaller's last message");
        context.Log.Write($"uninstaller says: {string.Join(" | ", SetupWindows.Texts(done))}");
        windows.Press(done, "OK");
        uninstaller.WaitForExit((int)WindowWait.TotalMilliseconds);
        ExpectUninstalled(context, removeData);
    }

    /// <summary>
    /// Removes any installed copy without a window and keeps Bastion's data, so a step can
    /// start from a PC where Bastion is not installed.
    /// </summary>
    public static void RemoveInstalledCopy(StepContext context)
    {
        if (!BastionInstall.IsInstalled())
            return;

        context.CloseApp();

        if (File.Exists(BastionInstall.Uninstaller()))
        {
            UninstallSilently(context, false);
            return;
        }

        // A copy the in-app installer of 0.5 or earlier made: its own uninstaller is the agent.
        string? command = RegistryProbe.Read(RegistryHive.LocalMachine, BastionInstall.OlderUninstallKey, "UninstallString") as string;
        context.Check(command != null, "The installed copy has no uninstaller.");
        int end = command!.IndexOf('"', 1);
        ShellResult result = Shell.Run(command[1..end], command[(end + 1)..].Trim().Split(' ', StringSplitOptions.RemoveEmptyEntries), null, InstallLimit, null);
        context.Check(result.ExitCode == 0, $"The older uninstaller ended with {result.ExitCode}: {result.Error} {result.Output}");
        context.Eventually(() => !BastionInstall.IsInstalled(), TimeSpan.FromMinutes(2), "the older copy to be removed");
    }

    private static SetupFiles Files(StepContext context)
    {
        SetupFiles? files = SetupFiles.Find(context.Paths);

        if (files == null)
            context.Skip("The run was started without -Setup, so there are no setup programs to test.");

        return files!;
    }

    private static string LogPath(StepContext context, string name)
    {
        string folder = Path.Join(context.Paths.Results, "setup");
        Directory.CreateDirectory(folder);
        return Path.Join(folder, $"{name}-{DateTime.Now:HHmmss}.log");
    }

    private static void Shot(StepContext context, string name)
    {
        string? path = ScreenShots.Save(context.Paths.Shots, $"setup-{name}");
        context.Log.Write(path == null ? $"no picture of {name}: the desktop could not be captured" : $"picture: {Path.GetFileName(path)}");
    }

    private static ShellResult RunSilently(StepContext context, string exe, string logName, params string[] extra)
    {
        string log = LogPath(context, logName);
        List<string> arguments = ["/VERYSILENT", "/SUPPRESSMSGBOXES", "/NORESTART", $"/LOG={log}"];
        arguments.AddRange(extra);
        context.Note($"run {Path.GetFileName(exe)} {string.Join(' ', arguments.Where(argument => !argument.StartsWith("/LOG=", StringComparison.Ordinal)))}");
        ShellResult result = Shell.Run(exe, arguments, Path.GetDirectoryName(exe), InstallLimit, null);
        context.Log.Write($"{Path.GetFileName(exe)} ended with {result.ExitCode}; its log is {Path.GetFileName(log)}");
        return result;
    }

    private static string SetupLog(StepContext context, string logName)
    {
        string? newest = Directory.EnumerateFiles(Path.Join(context.Paths.Results, "setup"), $"{logName}-*.log").OrderByDescending(File.GetLastWriteTimeUtc).FirstOrDefault();
        return newest == null ? string.Empty : File.ReadAllText(newest);
    }

    private static void UninstallSilently(StepContext context, bool removeData)
    {
        string log = LogPath(context, removeData ? "uninstall-silent-remove" : "uninstall-silent");
        List<string> arguments = ["/VERYSILENT", "/SUPPRESSMSGBOXES", "/NORESTART", $"/LOG={log}"];

        if (removeData)
            arguments.Add("/REMOVEDATA");

        context.Note($"run unins000.exe {string.Join(' ', arguments.Where(argument => !argument.StartsWith("/LOG=", StringComparison.Ordinal)))}");
        ShellResult result = Shell.Run(BastionInstall.Uninstaller(), arguments, null, InstallLimit, null);
        context.Check(result.ExitCode == 0, $"The uninstaller ended with {result.ExitCode}.");
        ExpectUninstalled(context, removeData);
    }

    private static void ExpectUninstalled(StepContext context, bool dataRemoved)
    {
        context.Eventually(() => !RegistryProbe.KeyExists(RegistryHive.LocalMachine, BastionInstall.UninstallKey), TimeSpan.FromMinutes(2), "the Installed apps entry to go");
        context.Eventually(() => !Directory.Exists(BastionInstall.Folder()), TimeSpan.FromMinutes(2), $"{BastionInstall.Folder()} to go");
        context.Check(!File.Exists(BastionInstall.Shortcut()) && !File.Exists(BastionInstall.DesktopShortcut()), "A Start menu or desktop shortcut is still there.");
        context.Check(!TaskProbe.Exists(BastionInstall.SignInTask) && !TaskProbe.Exists(BastionInstall.WeeklyTask) && !TaskProbe.Exists(BastionInstall.GameWatchTask), "An automatic scan task or the Game sessions task is still there.");
        context.Check(!RegistryProbe.KeyExists(RegistryHive.LocalMachine, BastionInstall.ProtocolKey) && !RegistryProbe.KeyExists(RegistryHive.LocalMachine, BastionInstall.NotificationKey), "The bastion-tweaker: link or the notification entry is still registered.");
        context.Equal(!dataRemoved, Directory.Exists(BastionInstall.DataFolder()), $"{BastionInstall.DataFolder()} is there");
        context.Pass($"uninstalled: folder, shortcuts, tasks and registry entries gone; settings and history {(dataRemoved ? "removed" : "kept")}");
    }

    /// <summary>
    /// What a person sees after installing: the files, the access list, the shortcuts, the
    /// Installed apps entry and the link, and Bastion's own check of its folder.
    /// </summary>
    private static void ExpectInstalled(StepContext context, string version, bool desktopIcon)
    {
        string folder = BastionInstall.Folder();
        context.Check(File.Exists(BastionInstall.AppExe()) && File.Exists(BastionInstall.AgentExe()) && File.Exists(BastionInstall.BackgroundExe()) && File.Exists(BastionInstall.Uninstaller()), $"BastionTweaker.exe, Bastion.Agent.exe, Bastion.Background.exe or the uninstaller is missing from {folder}.");
        context.Check(!Directory.EnumerateFiles(folder, "*.pdb", SearchOption.AllDirectories).Any(), "Debugging symbols were installed.");

        context.Check(AccessList.IsOwnedByAdministrators(folder), $"{folder} is not owned by the Administrators group: {AccessList.Describe(folder)}");
        List<string> open = [];

        foreach (string path in new[] { folder }.Concat(Directory.EnumerateFileSystemEntries(folder, "*", SearchOption.AllDirectories)))
        {
            IReadOnlyList<string> writers = AccessList.OtherWriters(path);

            if (writers.Count > 0)
                open.Add($"{path}: {string.Join(", ", writers)}");
        }

        context.Check(open.Count == 0, $"Accounts other than administrators can change: {string.Join("; ", open.Take(5))}");
        context.Log.Write($"access list of {folder}: {AccessList.Describe(folder)}");
        context.Pass("only administrators and SYSTEM can change the folder or anything in it");

        context.Equal(ProductName, RegistryProbe.Read(RegistryHive.LocalMachine, BastionInstall.UninstallKey, "DisplayName") as string, "the name in Installed apps");
        context.Equal(version, BastionInstall.InstalledVersion(), "the version in Installed apps");
        context.Equal(Publisher, RegistryProbe.Read(RegistryHive.LocalMachine, BastionInstall.UninstallKey, "Publisher") as string, "the publisher in Installed apps");
        string icon = RegistryProbe.Read(RegistryHive.LocalMachine, BastionInstall.UninstallKey, "DisplayIcon") as string ?? string.Empty;
        context.Check(icon.Contains(BastionInstall.AppExe(), StringComparison.OrdinalIgnoreCase), $"Installed apps takes its icon from {icon}, not BastionTweaker.exe.");
        using (Icon? shown = Icon.ExtractAssociatedIcon(BastionInstall.AppExe()))
            context.Check(shown != null, "BastionTweaker.exe has no icon for Installed apps to show.");
        context.Check(!RegistryProbe.KeyExists(RegistryHive.LocalMachine, BastionInstall.OlderUninstallKey), "The entry the 0.5 in-app installer wrote is still in Installed apps.");
        context.Pass($"Installed apps shows {ProductName} {version} by {Publisher} with Bastion's icon, once");

        string command = RegistryProbe.Read(RegistryHive.LocalMachine, BastionInstall.ProtocolKey + @"\shell\open\command", string.Empty) as string ?? string.Empty;
        context.Equal($"\"{BastionInstall.AppExe()}\" --link \"%1\"", command, "the bastion-tweaker: link's command");
        context.Check(File.Exists(BastionInstall.Shortcut()), $"There is no Start menu shortcut at {BastionInstall.Shortcut()}.");
        context.Equal(desktopIcon, File.Exists(BastionInstall.DesktopShortcut()), "a desktop shortcut is there");

        ShellResult check = Shell.Run(BastionInstall.AgentExe(), "check-install");
        context.Check(check.ExitCode == 0, $"Bastion's own check of its folder failed with {check.ExitCode}: {check.Error.Trim()} {check.Output.Trim()}");
        context.Pass($"Bastion's own check: {check.Output.Trim()}");
    }

    private static void CheckNoCrash(StepContext context, DateTime since)
    {
        string data = BastionInstall.DataFolder();
        string crash = Path.Join(data, CrashFile);
        context.Check(!File.Exists(crash) || File.GetLastWriteTime(crash) < since, $"Bastion wrote a crash record.{BastionApp.CrashReport()}");
        string crashes = Path.Join(data, "crashes");
        int kept = Directory.Exists(crashes) ? Directory.GetFiles(crashes, "crash-*.txt").Count(file => File.GetLastWriteTime(file) >= since) : 0;
        context.Equal(0, kept, "crash records kept since the step began");
        List<string> setAside = Directory.Exists(data) ? Directory.EnumerateFiles(data, "*", SearchOption.AllDirectories).Where(file => file.Contains(UnreadableMarker, StringComparison.OrdinalIgnoreCase)).ToList() : [];
        context.Check(setAside.Count == 0, $"Bastion set aside {string.Join(", ", setAside.Select(Path.GetFileName))} as unreadable.");
        context.Pass("no crash record, nothing set aside as unreadable");
    }

    /// <summary>
    /// Every file of the vault and the subscriptions list, with its SHA-256.
    /// </summary>
    private static string PersonalFiles()
    {
        string root = PersonalFolders.Root();
        IEnumerable<string> files = new[] { PersonalFolders.Vault(), PersonalFolders.Subscriptions() }.Where(Directory.Exists).SelectMany(folder => Directory.EnumerateFiles(folder, "*", SearchOption.AllDirectories));
        return string.Join("; ", files.Order(StringComparer.OrdinalIgnoreCase).Select(file => $"{Path.GetRelativePath(root, file)}={SetupFiles.Sha256(file)}"));
    }

    private static void RememberPersonal(StepContext context)
    {
        context.Set(PersonalKey, PersonalFiles());
    }

    private static void ExpectPersonalUnchanged(StepContext context)
    {
        string? before = context.TryGet(PersonalKey);
        context.Check(before != null, "The vault and subscriptions were not recorded before the step.");
        context.Equal(before, PersonalFiles(), "the vault's and the subscriptions' files");
        context.Pass("the vault and the subscriptions list are byte for byte as they were");
    }

    /// <summary>
    /// The vault opens with its password and the subscriptions list still lists what it did.
    /// </summary>
    private static void ExpectPersonalOpens(StepContext context, BastionApp app, IReadOnlyList<string> subscriptions)
    {
        app.Navigate("NavVault");
        context.Check(app.TryFind("VaultLockNow") == null, "The vault is open after Bastion started; it must start locked.");
        context.Eventually(() => app.TryFind("VaultUnlockPassword") != null || app.TryFind("VaultNewPassword") != null, TimeSpan.FromSeconds(60), "the Vault page to show the locked vault or the first-time screen");

        if (app.TryFind("VaultNewPassword") != null)
            throw new StepFailedException($"The Vault page offers to set up a new vault, though one was kept. {DescribeVault()}");

        VaultSteps.Unlock(context, app, VaultSteps.EnsureVaultPassword(context));
        IReadOnlyList<string> listed = SubscriptionSteps.Listed(app);
        context.Check(subscriptions.All(listed.Contains), $"Subscriptions lists {string.Join(", ", listed)}, not {string.Join(", ", subscriptions)}.");
        context.Pass($"the vault opens and Subscriptions lists {string.Join(", ", listed)}");
    }

    /// <summary>
    /// What is in the vault's folder, with each file's owner, for a vault Bastion did not find.
    /// </summary>
    private static string DescribeVault()
    {
        string folder = PersonalFolders.Vault();

        if (!Directory.Exists(folder))
            return $"{folder} is gone.";

        List<string> lines = [$"{folder}: owner {AccessList.Name(PersonalFolders.Owner(folder))}, {AccessList.Describe(folder)}"];

        foreach (string file in Directory.EnumerateFileSystemEntries(folder))
        {
            FileInfo info = new FileInfo(file);
            string size = (info.Attributes & FileAttributes.Directory) != 0 ? "folder" : $"{info.Length} bytes";
            lines.Add($"{Path.GetFileName(file)}: {size}, {info.Attributes}, owner {AccessList.Name(PersonalFolders.Owner(file))}");
        }

        string parent = PersonalFolders.Root();
        lines.Add($"{parent}: owner {AccessList.Name(PersonalFolders.Owner(parent))}, {new DirectoryInfo(parent).Attributes}");
        return string.Join(" | ", lines);
    }

    /// <summary>
    /// The installed Bastion that something other than the runner started after the time,
    /// once its window is up.
    /// </summary>
    private static BastionApp AttachInstalled(StepContext context, DateTime since, TimeSpan timeout)
    {
        int? found = null;
        context.Eventually(() => (found = InstalledBastion(since)) != null, timeout, "the installed Bastion to start");
        return context.AttachApp(found!.Value);
    }

    private static int? InstalledBastion(DateTime since)
    {
        foreach (Process process in Process.GetProcessesByName("Bastion"))
        {
            using (process)
            {
                try
                {
                    if (process.StartTime >= since.AddSeconds(-2) && string.Equals(process.MainModule?.FileName, BastionInstall.AppExe(), StringComparison.OrdinalIgnoreCase) && process.MainWindowHandle != IntPtr.Zero)
                        return process.Id;
                }
                catch (Exception exception) when (exception is System.ComponentModel.Win32Exception or InvalidOperationException)
                {
                    // Gone, or not readable yet.
                }
            }
        }

        return null;
    }

    private static bool IsRunning(string exe)
    {
        foreach (Process process in Process.GetProcessesByName(Path.GetFileNameWithoutExtension(exe)))
        {
            using (process)
            {
                try
                {
                    if (string.Equals(process.MainModule?.FileName, exe, StringComparison.OrdinalIgnoreCase))
                        return true;
                }
                catch (Exception exception) when (exception is System.ComponentModel.Win32Exception or InvalidOperationException)
                {
                    // Gone.
                }
            }
        }

        return false;
    }

    /// <summary>
    /// Records the temporary folder the setup program or the uninstaller runs from while it
    /// waits on a page, and checks that only administrators and SYSTEM may change it.
    /// </summary>
    private static void RecordTempFolder(StepContext context, DateTime since, string what)
    {
        string temp = Path.GetFullPath(Path.GetTempPath()).TrimEnd('\\');
        List<string> folders = [];

        foreach (Process process in Process.GetProcesses())
        {
            using (process)
            {
                try
                {
                    string? path = process.MainModule?.FileName;

                    if (path != null && process.StartTime >= since.AddSeconds(-2) && path.StartsWith(temp + "\\", StringComparison.OrdinalIgnoreCase))
                        folders.Add(Path.GetDirectoryName(path)!);
                }
                catch (Exception exception) when (exception is System.ComponentModel.Win32Exception or InvalidOperationException)
                {
                    // Not ours to read, or gone.
                }
            }
        }

        context.Check(folders.Count > 0, $"The {what} runs from no folder in {temp}.");

        foreach (string folder in folders.Distinct(StringComparer.OrdinalIgnoreCase))
        {
            context.Check(!string.Equals(folder, temp, StringComparison.OrdinalIgnoreCase), $"The {what} runs straight from {temp}, not a folder of its own.");
            context.Log.Write($"the {what} runs from {folder}: {AccessList.Describe(folder)}");
            IReadOnlyList<string> writers = AccessList.OtherWriters(folder);
            context.Check(writers.Count == 0, $"Accounts other than administrators can change the {what}'s folder {folder}: {string.Join(", ", writers)}");
            context.Pass($"the {what}'s temporary folder lets only administrators and SYSTEM change it");
        }
    }

    private static Process StartWizard(StepContext context, string setup, string logName, out DateTime since)
    {
        since = DateTime.Now;
        string log = LogPath(context, logName);
        context.Note($"open {Path.GetFileName(setup)}");
        return Process.Start(new ProcessStartInfo(setup, $"\"/LOG={log}\"") { UseShellExecute = false, WorkingDirectory = Path.GetDirectoryName(setup)! }) ?? throw new StepFailedException($"{Path.GetFileName(setup)} did not start.");
    }

    /// <summary>
    /// Welcome, Licence, Options, then Install, as a person clicks through them, recording
    /// what each page says. Returns on the Finish page.
    /// </summary>
    private static Window ClickThrough(StepContext context, SetupWindows windows, bool desktopIcon, bool startApp, DateTime since, bool record)
    {
        Window wizard = windows.Wizard(WindowWait);
        RecordPage(context, wizard, "welcome", record);

        if (record)
            RecordTempFolder(context, since, "setup program");

        windows.Press(wizard, "Next");
        RecordPage(context, wizard, "licence", record);
        windows.AcceptLicence(wizard);
        windows.Press(wizard, "Next");
        RecordPage(context, wizard, "options", record);
        windows.SetOption(wizard, DesktopIconIndex, DesktopIconOption, desktopIcon, false);
        windows.SetOption(wizard, StartAppIndex, StartAppOption, startApp, true);
        windows.Press(wizard, "Install");

        DateTime deadline = DateTime.UtcNow + InstallLimit;

        while (!windows.HasButton(wizard, "Finish") && DateTime.UtcNow < deadline)
        {
            Window? problem = windows.TryMessage(text => text.Length > 0);

            if (problem != null)
                throw new StepFailedException($"Setup showed a message while installing: {string.Join(" | ", SetupWindows.Texts(problem))}");

            // Programs still using Bastion's files after the close request: setup offers to
            // close them, and a person accepts.
            if (windows.HasButton(wizard, "Next"))
            {
                context.Finding($"Setup asked to close programs that use Bastion's files: {string.Join(" | ", SetupWindows.Texts(wizard))}");
                windows.Press(wizard, "Next");
            }

            Thread.Sleep(500);
        }

        context.Check(windows.HasButton(wizard, "Finish"), "The wizard did not reach its Finish page.");
        RecordPage(context, wizard, "finish", record);
        return wizard;
    }

    private static void RecordPage(StepContext context, Window wizard, string page, bool record)
    {
        context.Log.Write($"setup page {page}: {string.Join(" | ", SetupWindows.Texts(wizard))}");

        if (record)
            Shot(context, $"page-{page}");
    }

    private static Task CheckFiles(StepContext context)
    {
        SetupFiles files = Files(context);
        IReadOnlyList<string> problems = files.Problems();
        context.Check(problems.Count == 0, $"The setup files do not match what the build recorded: {string.Join(" ", problems)}");

        foreach (string setup in new[] { files.Current, files.CurrentArm64, files.OlderSetup })
        {
            FileVersionInfo info = FileVersionInfo.GetVersionInfo(setup);
            context.Log.Write($"{Path.GetFileName(setup)}: {SetupFiles.Sha256(setup)}, {SetupFiles.Unpadded(info.ProductName)} {SetupFiles.Unpadded(info.ProductVersion)} by {SetupFiles.Unpadded(info.CompanyName)}, \"{SetupFiles.Unpadded(info.FileDescription)}\", {SetupFiles.Unpadded(info.LegalCopyright)}");
        }

        context.Pass($"setup {files.Version} (x64 and ARM64), and older setup {files.Older} are the files the build recorded and say their versions");
        return Task.CompletedTask;
    }

    private static Task NotInstalled(StepContext context)
    {
        Files(context);
        RemoveInstalledCopy(context);
        context.Check(!BastionInstall.IsInstalled(), "Bastion is still installed.");

        BastionApp app = context.StartApp();
        app.Navigate("SettingsItem");
        app.FindText(context.Text("Settings_InstallTitle"), PageWait);
        context.Check(app.HasText(context.Text("Settings_InstallDetail")), "The Settings card does not say to download the setup program.");
        context.Check(app.TryFind("SettingsReleasePage") != null, "The Settings card has no Open release page button.");
        context.Check(app.TryFind("SettingsInstall") == null, "The Settings card still has the old Install button.");
        context.Check(!app.Find("SettingsScanAtSignIn").IsEnabled, "Scan when I sign in can be turned on although Bastion is not installed.");
        context.Pass("Settings sends a person to the setup program");

        VaultSteps.EnsureVault(context, context.Paths.AppExe);
        IReadOnlyList<string> subscriptions = SubscriptionSteps.EnsureOne(context, context.HasApp ? context.App : context.StartApp());
        context.CloseApp();
        RememberPersonal(context);
        context.Pass($"a vault and {subscriptions.Count} subscriptions to keep");
        return Task.CompletedTask;
    }

    private static Task Cancel(StepContext context)
    {
        SetupFiles files = Files(context);
        RemoveInstalledCopy(context);
        using Process setup = StartWizard(context, files.Current, "cancel", out DateTime since);
        using SetupWindows windows = new SetupWindows(context.Pace, context.Log);
        Window wizard = windows.Wizard(WindowWait);
        windows.Press(wizard, "Next");
        windows.AcceptLicence(wizard);
        windows.Press(wizard, "Next");
        windows.Wizard(WindowWait);
        context.Note("cancel on the Options page");
        windows.Press(wizard, "Cancel");
        Window sure = windows.Message(text => text.Contains("exit", StringComparison.OrdinalIgnoreCase), WindowWait, "setup's question whether to exit");
        context.Log.Write($"setup asks: {string.Join(" | ", SetupWindows.Texts(sure))}");
        windows.Press(sure, "Yes");
        context.Check(setup.WaitForExit((int)CloseWait.TotalMilliseconds), "Setup did not end after cancelling.");

        context.Check(!Directory.Exists(BastionInstall.Folder()), $"{BastionInstall.Folder()} was left behind.");
        context.Check(!RegistryProbe.KeyExists(RegistryHive.LocalMachine, BastionInstall.UninstallKey) && !RegistryProbe.KeyExists(RegistryHive.LocalMachine, BastionInstall.ProtocolKey), "A registry entry was left behind.");
        context.Check(!File.Exists(BastionInstall.Shortcut()) && !File.Exists(BastionInstall.DesktopShortcut()), "A shortcut was left behind.");
        string temp = Path.GetTempPath();
        List<string> left = Directory.EnumerateDirectories(temp, "is-*.tmp").Where(folder => Directory.GetCreationTime(folder) >= since.AddSeconds(-2)).ToList();
        context.Check(left.Count == 0, $"Setup left its temporary folder behind: {string.Join(", ", left)}");
        context.Pass("nothing is left behind after cancelling");
        return Task.CompletedTask;
    }

    private static Task Wizard(StepContext context)
    {
        SetupFiles files = Files(context);
        RemoveInstalledCopy(context);
        using Process setup = StartWizard(context, files.Current, "wizard", out DateTime since);
        using SetupWindows windows = new SetupWindows(context.Pace, context.Log);
        Window wizard = ClickThrough(context, windows, false, true, since, true);
        windows.Press(wizard, "Finish");
        context.Check(setup.WaitForExit((int)CloseWait.TotalMilliseconds), "Setup did not end after Finish.");
        context.Equal(0, setup.ExitCode, "setup's exit code");

        // "Start Bastion Tweaker when setup finishes" was left on.
        BastionApp app = AttachInstalled(context, since, StartWait);
        context.Pass("setup started the installed Bastion");
        context.CloseApp();
        ExpectInstalled(context, files.Version, false);
        CheckNoCrash(context, since);
        return Task.CompletedTask;
    }

    private static Task StartMenu(StepContext context)
    {
        if (!BastionInstall.IsInstalled())
            context.Skip("Bastion is not installed; the wizard step failed or did not run.");

        DateTime since = DateTime.Now;
        context.Note($"open {BastionInstall.Shortcut()}");
        Process.Start(new ProcessStartInfo(BastionInstall.Shortcut()) { UseShellExecute = true })?.Dispose();
        BastionApp app = AttachInstalled(context, since, StartWait);
        app.Navigate("SettingsItem");
        app.FindText(context.Text("Settings_InstalledTitle"), PageWait);
        context.Check(app.HasText(context.Text("Settings_InstalledDetail", BastionInstall.Folder())), "The Settings card does not say where Bastion is installed.");
        context.Check(!app.HasText(context.Text("Settings_AutoScanAgentNotVerified")), "Bastion says its agent did not pass its check.");
        AutomationElement signIn = app.Find("SettingsScanAtSignIn", PageWait);
        context.Check(signIn.IsEnabled, "Scan when I sign in cannot be turned on from the installed copy.");
        app.SetToggle(signIn, true);
        app.Settle();
        context.Eventually(() => TaskProbe.Exists(BastionInstall.SignInTask), PageWait, "the sign-in scan task");
        context.Pass("the installed copy passes its own check and turns on automatic scans");
        context.CloseApp();

        app = context.StartApp();
        app.Navigate("SettingsItem");
        app.FindText(context.Text("Settings_InstalledTitle"), PageWait);
        context.Check(app.HasText(context.Text("Settings_InstalledElsewhereDetail", BastionInstall.Folder())), "A portable copy beside the installed one does not point to the Start menu.");
        context.Pass("a portable copy points to the installed one");
        context.CloseApp();
        CheckNoCrash(context, since);
        return Task.CompletedTask;
    }

    private static List<int> ShellProcesses()
    {
        List<int> ids = [];

        foreach (string name in ShellPrograms.Concat(CommandLines))
        {
            foreach (Process process in Process.GetProcessesByName(name))
            {
                using (process)
                    ids.Add(process.Id);
            }
        }

        return ids;
    }

    /// <summary>
    /// The programs started since, that a link could have started: any of the shell
    /// programs, and a command line only when one of the given Bastion processes, or a
    /// program they started, is its parent. Each as "name (id), started by parent".
    /// </summary>
    private static List<string> StartedByLinks(HashSet<int> before, HashSet<int> bastions)
    {
        Dictionary<int, (string Name, int Parent)> all = [];

        using (System.Management.ManagementObjectSearcher searcher = new System.Management.ManagementObjectSearcher("SELECT ProcessId, ParentProcessId, Name FROM Win32_Process"))
        using (System.Management.ManagementObjectCollection results = searcher.Get())
        {
            foreach (System.Management.ManagementBaseObject process in results)
            {
                using (process)
                    all[(int)(uint)process["ProcessId"]] = (Path.GetFileNameWithoutExtension((string)process["Name"]), (int)(uint)process["ParentProcessId"]);
            }
        }

        HashSet<int> suspects = [.. bastions];
        List<string> found = [];

        foreach (int id in ShellProcesses().Where(id => !before.Contains(id)).Order())
        {
            if (!all.TryGetValue(id, out (string Name, int Parent) entry))
                continue;

            bool command = CommandLines.Contains(entry.Name, StringComparer.OrdinalIgnoreCase);

            if (command && !suspects.Contains(entry.Parent))
                continue;

            suspects.Add(id);
            string parent = all.TryGetValue(entry.Parent, out (string Name, int Parent) owner) ? owner.Name : "a program that has ended";
            found.Add($"{entry.Name} ({id}), started by {parent} ({entry.Parent})");
        }

        return found;
    }

    private static void OpenLink(StepContext context, string link)
    {
        context.Note($"open the link {(link.Length > 80 ? link[..80] + "…" : link)}");

        try
        {
            Process.Start(new ProcessStartInfo(link) { UseShellExecute = true })?.Dispose();
        }
        catch (System.ComponentModel.Win32Exception exception)
        {
            context.Note($"Windows did not open it: {exception.Message}");
        }
    }

    private static Task Links(StepContext context)
    {
        if (!BastionInstall.IsInstalled())
            context.Skip("Bastion is not installed.");

        context.CloseApp();
        DateTime since = DateTime.Now;
        OpenLink(context, "bastion-tweaker:startup");
        BastionApp app = AttachInstalled(context, since, StartWait);
        app.Find("StartupSearch", PageWait);
        context.Pass("bastion-tweaker:startup opens the Startup page");
        context.CloseApp();

        List<string> links = [.. HostileLinks, "bastion-tweaker:" + new string('a', 3000)];
        HashSet<int> shellsBefore = ShellProcesses().ToHashSet();
        HashSet<int> bastions = [];
        string[] dataBefore = Directory.EnumerateFiles(BastionInstall.DataFolder(), "*", SearchOption.AllDirectories).ToArray();

        foreach (string link in links)
        {
            DateTime opened = DateTime.Now;
            OpenLink(context, link);
            int? started = null;
            DateTime deadline = DateTime.Now + LinkWait;

            while (started == null && DateTime.Now < deadline)
            {
                started = InstalledBastion(opened);
                Thread.Sleep(500);
            }

            if (started == null)
            {
                context.Pass($"no Bastion window for {(link.Length > 60 ? link[..60] + "…" : link)}");
                continue;
            }

            bastions.Add(started.Value);
            app = context.AttachApp(started.Value);
            app.Settle();
            context.Check(app.TryFind("StartupSearch") == null, $"{link} opened the Startup page.");
            context.Check(app.TryFind("VaultUnlockPassword") == null && app.TryFind("VaultNewPassword") == null, $"{link} opened the Vault page.");
            context.Check(!app.HasText("Contoso Updater") && !app.HasText("Fabrikam CI deploy token"), $"{link} started sample data mode.");
            context.CloseApp();
            context.Pass($"{(link.Length > 60 ? link[..60] + "…" : link)} opens Home, not sample data");
        }

        List<string> shells = StartedByLinks(shellsBefore, bastions);
        context.Check(shells.Count == 0, $"A link started a command line or another program: {string.Join("; ", shells)}.");
        List<string> newFiles = Directory.EnumerateFiles(BastionInstall.DataFolder(), "*", SearchOption.AllDirectories).Except(dataBefore, StringComparer.OrdinalIgnoreCase).Where(file => file.Contains("evil", StringComparison.OrdinalIgnoreCase) || file.Contains("calc", StringComparison.OrdinalIgnoreCase) || file.Contains("cmd", StringComparison.OrdinalIgnoreCase)).ToList();
        context.Check(newFiles.Count == 0, $"A link's text reached a file name: {string.Join(", ", newFiles)}");
        context.Pass($"{links.Count} hostile links opened Home or nothing, started no other program and named no file");
        CheckNoCrash(context, since);
        return Task.CompletedTask;
    }

    private static Task Repair(StepContext context)
    {
        SetupFiles files = Files(context);

        if (!BastionInstall.IsInstalled())
            context.Skip("Bastion is not installed.");

        DateTime since = DateTime.Now;
        string background = BastionInstall.BackgroundExe();
        BastionApp app = context.StartAppFrom(BastionInstall.AppExe());
        int appId = app.ProcessId;
        app.Navigate("NavGaming");
        app.Click(app.Find("GamingModeAutomatic", PageWait));
        app.Settle();
        context.Eventually(() => IsRunning(background), PageWait, "the background program's game watcher to start");
        context.Pass("Bastion and its background program are running");

        // A file gone and a file changed, as a damaged copy would have.
        File.Delete(Path.Join(BastionInstall.Folder(), "LICENSE"));
        File.AppendAllText(Path.Join(BastionInstall.Folder(), "README.md"), "changed");
        ShellResult broken = Shell.Run(BastionInstall.AgentExe(), "check-install");
        context.Log.Write($"check-install on the damaged copy: {broken.ExitCode} {broken.Output.Trim()} {broken.Error.Trim()}");

        using Process setup = StartWizard(context, files.Current, "repair", out DateTime started);
        using SetupWindows windows = new SetupWindows(context.Pace, context.Log);
        Window wizard = ClickThrough(context, windows, false, false, started, false);
        windows.Press(wizard, "Finish");
        context.Check(setup.WaitForExit((int)CloseWait.TotalMilliseconds), "Setup did not end after Finish.");
        context.Equal(0, setup.ExitCode, "setup's exit code");
        context.CloseApp();

        context.Check(!ProcessProbe.Exists(appId), "The Bastion that was open is still running after setup.");
        context.Check(!IsRunning(background), "The background program is still running after setup.");
        string log = SetupLog(context, "repair");
        context.Check(log.Contains("Sent the close request.", StringComparison.Ordinal), "Setup did not send the close request.");
        context.Log.Write("setup log: " + string.Join(" | ", log.Split('\n').Where(line => line.Contains("close", StringComparison.OrdinalIgnoreCase) || line.Contains("Waited", StringComparison.Ordinal) || line.Contains("Restart Manager", StringComparison.OrdinalIgnoreCase) || line.Contains("Installed version", StringComparison.Ordinal)).Select(line => line.Trim())));
        context.Pass("setup asked Bastion and its background program to close, and they did");

        context.Check(File.Exists(Path.Join(BastionInstall.Folder(), "LICENSE")), "The removed file was not put back.");
        context.Check(!File.ReadAllText(Path.Join(BastionInstall.Folder(), "README.md")).EndsWith("changed", StringComparison.Ordinal), "The changed file was not put back.");
        context.Check(TaskProbe.Exists(BastionInstall.SignInTask) && TaskProbe.Exists(BastionInstall.GameWatchTask), "The sign-in scan task or the Game sessions task is gone after repairing.");
        ExpectInstalled(context, files.Version, false);

        app = context.StartAppFrom(BastionInstall.AppExe());
        app.Navigate("NavGaming");
        app.Click(app.Find("GamingModeOff", PageWait));
        app.Settle();
        context.Eventually(() => !TaskProbe.Exists(BastionInstall.GameWatchTask) && !IsRunning(background), PageWait, "game sessions to be off again");
        context.CloseApp();
        CheckNoCrash(context, since);
        return Task.CompletedTask;
    }

    private static Task OlderRefused(StepContext context)
    {
        SetupFiles files = Files(context);

        if (!BastionInstall.IsInstalled())
            context.Skip("Bastion is not installed.");

        string before = BastionInstall.InstalledVersion() ?? string.Empty;
        string hash = SetupFiles.Sha256(BastionInstall.AppExe());
        using (Process setup = StartWizard(context, files.OlderSetup, "older", out DateTime _))
        using (SetupWindows windows = new SetupWindows(context.Pace, context.Log))
        {
            Window refusal = windows.Message(text => text.Contains("older", StringComparison.OrdinalIgnoreCase), WindowWait, "setup's refusal");
            string said = string.Join(" | ", SetupWindows.Texts(refusal));
            context.Log.Write($"older setup says: {said}");
            Shot(context, "older-refused");
            context.Check(said.Contains($"{ProductName} {before} is already installed", StringComparison.Ordinal) && said.Contains(files.Older, StringComparison.Ordinal) && said.Contains("changes nothing", StringComparison.Ordinal), $"The refusal does not say plainly what happened: {said}");
            windows.Press(refusal, "OK");
            context.Check(setup.WaitForExit((int)CloseWait.TotalMilliseconds), "The older setup did not end after its message.");
            context.Equal(RefusedExitCode, setup.ExitCode, "the older setup's exit code");
            context.Check(windows.TryWizard() == null, "The older setup showed its wizard after refusing.");
        }

        ShellResult silent = RunSilently(context, files.OlderSetup, "older-silent");
        context.Equal(RefusedExitCode, silent.ExitCode, "the older setup's exit code when silent");
        context.Equal(before, BastionInstall.InstalledVersion(), "the installed version");
        context.Equal(hash, SetupFiles.Sha256(BastionInstall.AppExe()), "BastionTweaker.exe's SHA-256");
        context.Pass($"the {files.Older} setup refused over {before} and changed nothing");
        return Task.CompletedTask;
    }

    private static Task UninstallKeep(StepContext context)
    {
        if (!BastionInstall.IsInstalled())
            context.Skip("Bastion is not installed.");

        context.CloseApp();
        RememberPersonal(context);
        string settings = KeptSettings(BastionInstall.ReadDataFile("app.json"));
        UninstallLikeAPerson(context, false);
        context.Equal(settings, KeptSettings(BastionInstall.ReadDataFile("app.json")), "Bastion's settings other than the automatic scans and game sessions, which uninstalling turns off with their tasks");
        ExpectPersonalUnchanged(context);
        return Task.CompletedTask;
    }

    /// <summary>
    /// The settings file without the choices whose tasks the uninstaller removes.
    /// </summary>
    private static string KeptSettings(string json)
    {
        if (System.Text.Json.Nodes.JsonNode.Parse(json) is not System.Text.Json.Nodes.JsonObject settings)
            return json;

        foreach (string name in new[] { "scanAtSignIn", "scanWeekly", "gaming" })
            settings.Remove(name);

        return settings.ToJsonString();
    }

    private static Task Silent(StepContext context)
    {
        SetupFiles files = Files(context);
        RemoveInstalledCopy(context);
        DateTime since = DateTime.Now;
        InstallSilently(context, files.Current, true);
        context.Check(InstalledBastion(since) == null, "A silent install started Bastion.");
        ExpectInstalled(context, files.Version, true);
        context.Pass("the silent install made a desktop icon and started nothing");

        RememberPersonal(context);
        UninstallSilently(context, true);
        ExpectPersonalUnchanged(context);
        return Task.CompletedTask;
    }

    private static Task UninstallRemove(StepContext context)
    {
        SetupFiles files = Files(context);
        RemoveInstalledCopy(context);
        DateTime since = DateTime.Now;
        InstallSilently(context, files.Current);
        BastionApp app = context.StartAppFrom(BastionInstall.AppExe());
        IReadOnlyList<string> subscriptions = SubscriptionSteps.Listed(app);
        ExpectPersonalOpens(context, app, subscriptions);
        context.CloseApp();
        CheckNoCrash(context, since);

        RememberPersonal(context);
        UninstallLikeAPerson(context, true);
        ExpectPersonalUnchanged(context);

        InstallSilently(context, files.Current);
        app = context.StartAppFrom(BastionInstall.AppExe());
        ExpectPersonalOpens(context, app, subscriptions);
        context.CloseApp();
        context.Pass("the vault and subscriptions open after an uninstall that removed the settings and history");
        return Task.CompletedTask;
    }

    private static Task Arm64Refused(StepContext context)
    {
        SetupFiles files = Files(context);

        if (System.Runtime.InteropServices.RuntimeInformation.OSArchitecture == System.Runtime.InteropServices.Architecture.Arm64)
            context.Skip("This test machine is an ARM64 PC.");

        string? before = BastionInstall.InstalledVersion();
        ShellResult result = RunSilently(context, files.CurrentArm64, "arm64");
        context.Check(result.ExitCode != 0, "The ARM64 setup program installed on an x64 PC.");
        context.Equal(before, BastionInstall.InstalledVersion(), "the installed version");
        context.Pass($"the ARM64 setup program refused on x64 ({result.ExitCode}) and changed nothing");
        return Task.CompletedTask;
    }

    /// <summary>
    /// Opens the vault and starts a game session that holds a busy program back, in the
    /// copy of Bastion that is open, as a person would be in the middle of when an upgrade
    /// arrives.
    /// </summary>
    private static (Process Game, Process Busy) BusyMoment(StepContext context, BastionApp app)
    {
        GamingSteps.AddTestGame(context, app);
        app.Navigate("NavVault");
        VaultSteps.Unlock(context, app, VaultSteps.EnsureVaultPassword(context));
        return GamingSteps.StartHeldSession(context, app);
    }

    /// <summary>
    /// The same moment with game sessions on Automatic: the background program's watcher
    /// runs and holds the busy program back, while the app stays open with the vault open.
    /// </summary>
    private static (Process Game, Process Busy) AutomaticMoment(StepContext context, BastionApp app)
    {
        GamingSteps.AddTestGame(context, app);
        app.Click(app.Find("GamingModeAutomatic", PageWait));
        app.Settle();
        context.Eventually(() => IsRunning(BastionInstall.BackgroundExe()), PageWait, "the background program's game watcher to start");
        context.Check(TaskProbe.Exists(BastionInstall.GameWatchTask), "Automatic made no Game sessions task.");
        app.Navigate("NavVault");
        VaultSteps.Unlock(context, app, VaultSteps.EnsureVaultPassword(context));
        (Process Game, Process Busy) session = GamingSteps.StartHeldSession(context, app, false);
        context.Pass("the background program holds the busy program back while the app is open with the vault open");
        return session;
    }

    /// <summary>
    /// After an upgrade during a session: the new Bastion starts with the vault locked and
    /// opening, the subscriptions listed, the busy program put back, and no crash.
    /// </summary>
    private static void AfterUpgrade(StepContext context, (Process Game, Process Busy) session, IReadOnlyList<string> subscriptions, DateTime since)
    {
        BastionApp app = context.StartAppFrom(BastionInstall.AppExe());
        GamingSteps.ExpectPutBack(context, session.Busy.Id);
        ExpectPersonalOpens(context, app, subscriptions);
        app.Navigate("NavHistory");
        app.Settle();
        context.Log.Write($"History after the upgrade: {string.Join(" | ", app.Texts().Take(30))}");

        // The game is still running, so the new Bastion's session goes on until it closes.
        GamingSteps.StopGame(session.Game);
        GamingSteps.RemoveTestGame(context, app);
        context.CloseApp();
        CheckNoCrash(context, since);
    }

    private static Task OverOlder(StepContext context)
    {
        SetupFiles files = Files(context);
        RemoveInstalledCopy(context);
        DateTime since = DateTime.Now;
        InstallSilently(context, files.OlderSetup);
        ExpectInstalled(context, files.Older, false);

        BastionApp app = context.StartAppFrom(BastionInstall.AppExe());
        app.Navigate("SettingsItem");
        app.SetToggle(app.Find("SettingsScanWeekly", PageWait), true);
        app.Settle();
        context.Eventually(() => TaskProbe.Exists(BastionInstall.WeeklyTask), PageWait, "the weekly scan task");
        IReadOnlyList<string> subscriptions = SubscriptionSteps.Listed(app);
        (Process Game, Process Busy) session = AutomaticMoment(context, app);
        int appId = app.ProcessId;

        try
        {
            InstallSilently(context, files.Current);
            context.Check(!ProcessProbe.Exists(appId), $"The {files.Older} Bastion is still running after setup.");
            context.Check(!IsRunning(BastionInstall.BackgroundExe()), "The background program is still running after setup.");
            string log = SetupLog(context, $"install-{Path.GetFileNameWithoutExtension(files.Current)}");
            context.Check(log.Contains("Sent the close request.", StringComparison.Ordinal), "Setup did not send the close request.");
            context.Log.Write("setup log: " + string.Join(" | ", log.Split('\n').Where(line => line.Contains("close", StringComparison.OrdinalIgnoreCase) || line.Contains("Waited", StringComparison.Ordinal) || line.Contains("Restart Manager", StringComparison.OrdinalIgnoreCase) || line.Contains("Installed version", StringComparison.Ordinal)).Select(line => line.Trim())));
            context.CloseApp();

            // Asked to close, the older background program ended its session itself and put
            // the busy program back before it closed.
            GamingSteps.ExpectPutBack(context, session.Busy.Id);
            context.Pass($"the {files.Older} Bastion and its background program heard the close request and put everything back before closing");
            ExpectInstalled(context, files.Version, false);
            context.Check(TaskProbe.Exists(BastionInstall.WeeklyTask) && TaskProbe.Exists(BastionInstall.GameWatchTask), "The weekly scan task or the Game sessions task is gone after the upgrade.");
            context.Check(!TaskProbe.Exists(BastionInstall.SignInTask), "Setup made a sign-in task that did not exist before.");
            context.Pass("the tasks that existed are kept, and no others are made");
            AfterUpgrade(context, session, subscriptions, since);
        }
        finally
        {
            GamingSteps.EndSession(session);
        }

        return Task.CompletedTask;
    }

    /// <summary>
    /// Marks a copy of the setup program as a browser marks a download, then opens it twice:
    /// from the person's own standard rights, recording what Windows shows before the
    /// administrator prompt (which stays on the secure desktop and is not answered), and
    /// from the runner, clicking through what Windows shows to install and start Bastion.
    /// </summary>
    private static Task Downloaded(StepContext context)
    {
        SetupFiles files = Files(context);
        context.CloseApp();
        string downloads = Path.Join(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "Downloads");
        Directory.CreateDirectory(downloads);
        string copy = Path.Join(downloads, Path.GetFileName(files.Current));
        File.Copy(files.Current, copy, true);
        File.WriteAllText(copy + ":Zone.Identifier", "[ZoneTransfer]\r\nZoneId=3\r\nReferrerUrl=https://github.com/xmoxd/BastionTweaker/releases\r\nHostUrl=https://github.com/xmoxd/BastionTweaker/releases/download/v" + files.Version + "/" + Path.GetFileName(files.Current) + "\r\n");
        Seed.GiveToUser(copy);
        context.Pass($"{copy} is marked as downloaded from the internet");

        using SetupWindows windows = new SetupWindows(context.Pace, context.Log);
        HashSet<string> before = windows.Shown().ToHashSet(StringComparer.Ordinal);

        StandardRights.Open(context.Paths.Work, copy);
        bool consent = false;
        DateTime deadline = DateTime.UtcNow + WindowWait;
        List<string> seen = [];

        while (DateTime.UtcNow < deadline && !consent)
        {
            foreach (string window in windows.Shown().Where(window => !before.Contains(window)))
            {
                if (!seen.Contains(window))
                {
                    seen.Add(window);
                    context.Log.Write($"Windows shows: {window}");
                    Shot(context, $"downloaded-{seen.Count}");
                }
            }

            Window? smartScreen = windows.TopWindows().FirstOrDefault(window => SetupWindows.Texts(window).Any(text => text.Contains("Windows protected your PC", StringComparison.Ordinal)));

            if (smartScreen != null)
            {
                context.Log.Write($"SmartScreen says: {string.Join(" | ", SetupWindows.Texts(smartScreen))}");
                windows.Press(smartScreen, "More info");
                context.Log.Write($"SmartScreen then says: {string.Join(" | ", SetupWindows.Texts(smartScreen))}");
                Shot(context, "downloaded-smartscreen");
                windows.Press(smartScreen, "Run anyway");
            }

            Window? warning = windows.TopWindows().FirstOrDefault(window => (window.Properties.Name.ValueOrDefault ?? string.Empty).Contains("Security Warning", StringComparison.Ordinal));

            if (warning != null)
            {
                context.Log.Write($"Windows asks: {string.Join(" | ", SetupWindows.Texts(warning))}");
                Shot(context, "downloaded-warning");
                windows.Press(warning, "Run");
            }

            consent = ConsentPrompt.IsShown();
            Thread.Sleep(500);
        }

        context.Check(consent, $"Windows did not ask for administrator permission for the downloaded setup program. It showed: {string.Join(" | ", seen)}");
        context.Note("Windows asks for administrator permission on the secure desktop; the test does not answer it");
        context.Check(ConsentPrompt.Dismiss(), "The administrator prompt could not be closed.");
        Thread.Sleep(TimeSpan.FromSeconds(3));

        foreach (Window window in windows.TopWindows().Where(window => !before.Contains(SetupWindows.Describe(window))).ToList())
        {
            context.Log.Write($"after the prompt was declined, Windows shows: {SetupWindows.Describe(window)}: {string.Join(" | ", SetupWindows.Texts(window))}");

            if (windows.HasButton(window, "OK"))
                windows.Press(window, "OK");
        }

        foreach (Process left in Process.GetProcessesByName(Path.GetFileNameWithoutExtension(copy)))
        {
            using (left)
            {
                context.Log.Write($"setup process {left.Id} still running after the prompt was declined; ending it");
                left.Kill();
            }
        }
        context.Pass($"from standard rights Windows showed {(seen.Count == 0 ? "nothing before" : string.Join("; ", seen) + ", then")} its administrator prompt");

        // From the runner, which already has administrator rights, as a person who said yes.
        RemoveInstalledCopy(context);
        DateTime since = DateTime.Now;
        before = windows.Shown().ToHashSet(StringComparer.Ordinal);
        context.Note($"open {copy}");
        Process.Start(new ProcessStartInfo(copy) { UseShellExecute = true, WorkingDirectory = downloads })?.Dispose();
        deadline = DateTime.UtcNow + WindowWait;

        while (DateTime.UtcNow < deadline && windows.TryWizard() == null)
        {
            Window? smartScreen = windows.TopWindows().FirstOrDefault(window => SetupWindows.Texts(window).Any(text => text.Contains("Windows protected your PC", StringComparison.Ordinal)));

            if (smartScreen != null)
            {
                windows.Press(smartScreen, "More info");
                windows.Press(smartScreen, "Run anyway");
            }

            Window? warning = windows.TopWindows().FirstOrDefault(window => (window.Properties.Name.ValueOrDefault ?? string.Empty).Contains("Security Warning", StringComparison.Ordinal));

            if (warning != null)
                windows.Press(warning, "Run");

            Thread.Sleep(500);
        }

        context.Log.Write($"Windows showed, from administrator rights: {string.Join(" | ", windows.Shown().Where(window => !before.Contains(window)))}");
        Window wizard = ClickThrough(context, windows, false, true, since, false);
        windows.Press(wizard, "Finish");
        BastionApp app = AttachInstalled(context, since, StartWait);
        app.Navigate("SettingsItem");
        app.FindText(context.Text("Settings_InstalledTitle"), PageWait);
        context.Pass("the downloaded setup program installed Bastion, which runs and passes its check");
        context.CloseApp();
        ExpectInstalled(context, files.Version, false);
        CheckNoCrash(context, since);
        File.Delete(copy);
        return Task.CompletedTask;
    }
    #endregion
}
