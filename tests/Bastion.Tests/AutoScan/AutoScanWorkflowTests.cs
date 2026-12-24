using System.Xml.Linq;
using Bastion.Core.Enums;
using Bastion.Core.Models;
using Bastion.Core.Services;
using Bastion.Tests.Doubles;
using Bastion.Tests.Fixtures;
using Bastion.Windows.AutoScan;
using Bastion.Windows.Gaming;
using Bastion.Windows.Install;
using Bastion.Windows.Services;
using Bastion.Windows.Settings;
using Bastion.Windows.Unlock;

namespace Bastion.Tests.AutoScan;

/// <summary>
/// Automatic scans: tasks are created only from the installed copy (rule 10), each runs
/// the installed agent with a fixed command line, a run never measures or cleans the
/// component store and cleans only when asked, and the notification reads as designed.
/// </summary>
public sealed class AutoScanWorkflowTests : IDisposable
{
    #region Constants
    private const string InstalledFolder = @"C:\Program Files\Bastion Tweaker";
    #endregion

    #region Fields
    private readonly TweakMachine tweaks = new TweakMachine();
    private readonly FakeUnlockMachine machine = new FakeUnlockMachine();
    private readonly FakeAutoScanScheduler scheduler = new FakeAutoScanScheduler();
    private readonly FakeCleaningEngine engine = new FakeCleaningEngine();
    private readonly SettingsStore settings;
    private readonly AutoScanSummaryStore summaries;
    private readonly PendingDeleteStore pending;
    private readonly AutoScanManager manager;
    private readonly AutoScanRunner runner;
    private readonly UnlockManager unlockManager;
    private readonly ActiveSessionStore sessions;
    #endregion

    public AutoScanWorkflowTests()
    {
        FixedAppDataFolder appData = new FixedAppDataFolder(tweaks.Folder.Root);
        settings = new SettingsStore(appData, TestResets.SetAside());
        summaries = new AutoScanSummaryStore(appData, TestResets.SetAside());
        pending = new PendingDeleteStore(appData, TestResets.SetAside());
        manager = new AutoScanManager(settings, scheduler, machine, pending);
        FakeServiceHost services = new FakeServiceHost();
        UnlockLocations locations = new UnlockLocations { WindowsDirectory = @"C:\Windows", ProgramFilesFolders = [@"C:\Program Files"], ProtectedFolders = [], BastionFolders = [InstalledFolder], BastionProcessId = 4242, AntivirusFolders = [] };
        unlockManager = new UnlockManager(machine, machine, new UnlockPolicy(locations), new ServiceManager(services, services, new ServiceJournal(appData, TestResets.SetAside()), tweaks.Time), pending, new UnlockJournal(appData, TestResets.SetAside()), machine, scheduler, tweaks.Time);
        sessions = new ActiveSessionStore(appData, TestResets.SetAside());
        runner = new AutoScanRunner(engine, settings, machine, unlockManager, tweaks.Manager, summaries, scheduler, tweaks.Time, new SessionScanPause(sessions, appData));
        engine.NextScan = Scan(safeBytes: 10522669875, reviewBytes: 2791728742);
        engine.NextRun = new CleanRun { Id = "run", BytesFreed = 10522669875 };
    }

    #region Public Methods
    [Fact]
    public void TurningAScanOnFromACopyOutsideTheInstalledFolderCreatesNoTask()
    {
        machine.Installed = true;
        machine.RunningInstalled = false;

        AutoScanSaveResult result = manager.Save(new AutoScanSettings(true, true, false));

        Assert.Equal(AutoScanSaveResult.NeedsInstall, result);
        Assert.Empty(scheduler.Calls);
        Assert.Equal(new AutoScanSettings(false, false, false), manager.Read());
        Assert.False(manager.CanSchedule());
    }

    [Fact]
    public void AnInstalledAgentThatDoesNotMatchTheBuildGetsNoTask()
    {
        machine.Installed = true;
        machine.AgentProblem = "Bastion.Agent.dll does not match this build.";

        Assert.Equal(AutoScanSaveResult.AgentNotVerified, manager.Save(new AutoScanSettings(true, false, false)));
        Assert.Empty(scheduler.Calls);
    }

    [Fact]
    public void FromTheInstalledCopyTheTasksFollowTheChoicesAndTurningOffAlwaysWorks()
    {
        machine.Installed = true;

        Assert.Equal(AutoScanSaveResult.Saved, manager.Save(new AutoScanSettings(true, false, true)));
        Assert.Equal([AutoScanTrigger.SignIn], scheduler.Registered);
        Assert.Equal(new AutoScanSettings(true, false, true), manager.Read());

        machine.RunningInstalled = false;

        Assert.Equal(AutoScanSaveResult.Saved, manager.Save(new AutoScanSettings(false, false, false)));
        Assert.Empty(scheduler.Registered);
    }

    [Fact]
    public async Task RemindersKeepTheSignInTaskWithScansOffAndOnlyRemindersAreShownAsync()
    {
        machine.Installed = true;

        manager.SetReminders(true);
        Assert.Equal([AutoScanTrigger.SignIn], scheduler.Registered);
        Assert.True(settings.Load().RemindersAtSignIn);

        Assert.Equal(AutoScanSaveResult.Saved, manager.Save(new AutoScanSettings(false, true, false)));
        Assert.Contains(AutoScanTrigger.SignIn, scheduler.Registered);

        AutoScanRun run = await runner.RunAsync(AutoScanTrigger.SignIn, TestContext.Current.CancellationToken);
        Assert.Equal(AutoScanRunResult.TurnedOff, run.Result);
        Assert.Contains(AutoScanTrigger.SignIn, scheduler.Registered);
        Assert.Equal(0, engine.ScanCount);

        manager.SetReminders(false);
        Assert.DoesNotContain(AutoScanTrigger.SignIn, scheduler.Registered);
        Assert.False(settings.Load().RemindersAtSignIn);
    }

    [Fact]
    public void WithoutTheInstalledCopyRemindersAreRememberedButNoTaskIsMade()
    {
        machine.Installed = true;
        machine.RunningInstalled = false;

        manager.SetReminders(true);

        Assert.Empty(scheduler.Calls);
        Assert.True(settings.Load().RemindersAtSignIn);
    }

    [Fact]
    public void OnlyRemindersWhoseDayCameAndThatWereNotShownAreShownAFewAtATime()
    {
        DateOnly today = new DateOnly(2027, 1, 20);
        List<ScheduledReminder> reminders = [.. Enumerable.Range(0, 9).Select(day => new ScheduledReminder($"r{day}", today.AddDays(day - 6), "t", "b"))];

        List<ScheduledReminder> due = ReminderSelection.DueNow(reminders, new HashSet<string>(["r4"], StringComparer.Ordinal), today);

        Assert.Equal(["r3", "r5", "r6"], due.Select(reminder => reminder.Id));
        Assert.Equal(["r4", "r3", "r5", "r6"], ReminderSelection.KeepShown(reminders, new HashSet<string>(["r4", "gone"], StringComparer.Ordinal), due));
    }

    [Fact]
    public void TheSchedulerItselfRefusesWhenNotRunningFromTheInstalledFolder()
    {
        machine.Installed = true;
        machine.RunningInstalled = false;

        Assert.Throws<InvalidOperationException>(() => new WindowsAutoScanScheduler(machine).Register(AutoScanTrigger.Weekly));
    }

    [Theory]
    [InlineData(AutoScanTrigger.SignIn, "sign-in")]
    [InlineData(AutoScanTrigger.Weekly, "weekly")]
    public void EachTaskRunsOnlyTheInstalledAgentWithAFixedCommandLineAndHighestPrivileges(AutoScanTrigger trigger, string arguments)
    {
        XNamespace task = "http://schemas.microsoft.com/windows/2004/02/mit/task";

        XDocument document = XDocument.Parse(AutoScanTaskDefinition.Build(trigger, InstalledFolder));
        XElement exec = document.Descendants(task + "Exec").Single();
        XElement principal = document.Descendants(task + "Principal").Single();

        Assert.Equal($"\"{InstalledFolder}\\Bastion.Background.exe\"", exec.Element(task + "Command")!.Value);
        Assert.Equal(arguments, exec.Element(task + "Arguments")!.Value);
        Assert.Equal(InstalledFolder, exec.Element(task + "WorkingDirectory")!.Value);
        Assert.Equal("HighestAvailable", principal.Element(task + "RunLevel")!.Value);
        Assert.Equal("S-1-5-32-544", principal.Element(task + "GroupId")!.Value);
        Assert.Equal(Path.Join(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), "Bastion Tweaker"), new InstallLocation().InstalledFolder);
    }

    [Fact]
    public async Task AGameSessionThatPausesScansHoldsTheScanBackUntilItEndsAsync()
    {
        machine.Installed = true;
        settings.Save(new AppSettings { ScanWeekly = true });
        sessions.Write(new ActiveSession { Id = "session", GameName = "Adventure Works Racing", GamePath = @"D:\Games\AWR", StartedAt = tweaks.Time.GetUtcNow(), ScansPaused = true });

        Task<AutoScanRun> running = runner.RunAsync(AutoScanTrigger.Weekly, TestContext.Current.CancellationToken);
        await Task.Delay(300, TestContext.Current.CancellationToken);
        Assert.False(running.IsCompleted);
        Assert.Equal(0, engine.ScanCount);

        sessions.Clear();
        AutoScanRun run = await running.WaitAsync(TimeSpan.FromSeconds(10), TestContext.Current.CancellationToken);

        Assert.Equal(AutoScanRunResult.Done, run.Result);
        Assert.Equal(1, engine.ScanCount);
    }

    [Fact]
    public async Task AGameSessionThatLeavesScansAloneDoesNotDelayThemAsync()
    {
        machine.Installed = true;
        settings.Save(new AppSettings { ScanWeekly = true });
        sessions.Write(new ActiveSession { Id = "session", GameName = "Adventure Works Racing", GamePath = @"D:\Games\AWR", StartedAt = tweaks.Time.GetUtcNow(), ScansPaused = false });

        AutoScanRun run = await runner.RunAsync(AutoScanTrigger.Weekly, TestContext.Current.CancellationToken);

        Assert.Equal(AutoScanRunResult.Done, run.Result);
    }

    [Fact]
    public void TheGameSessionTaskRunsTheBackgroundWatcherForTheWholeSignInAtNormalPriority()
    {
        XDocument task = XDocument.Parse(AutoScanTaskDefinition.Build(AutoScanTrigger.GameWatch, InstalledFolder));
        XNamespace ns = "http://schemas.microsoft.com/windows/2004/02/mit/task";

        Assert.Equal("game-watch", task.Descendants(ns + "Arguments").Single().Value);
        Assert.Single(task.Descendants(ns + "LogonTrigger"));
        Assert.Empty(task.Descendants(ns + "Delay"));
        Assert.Equal("PT0S", task.Descendants(ns + "ExecutionTimeLimit").Single().Value);
        Assert.Equal("5", task.Descendants(ns + "Priority").Single().Value);
        Assert.Equal("IgnoreNew", task.Descendants(ns + "MultipleInstancesPolicy").Single().Value);
        Assert.Equal("HighestAvailable", task.Descendants(ns + "RunLevel").Single().Value);
        Assert.Equal("Game sessions", AutoScanTaskDefinition.TaskName(AutoScanTrigger.GameWatch));
    }

    [Fact]
    public async Task AnAutomaticScanOutsideTheInstalledFolderDoesNothingAsync()
    {
        machine.Installed = false;
        settings.Save(new AppSettings { ScanAtSignIn = true });

        AutoScanRun run = await runner.RunAsync(AutoScanTrigger.SignIn, TestContext.Current.CancellationToken);

        Assert.Equal(AutoScanRunResult.NotInstalled, run.Result);
        Assert.Equal(0, engine.ScanCount);
    }

    [Fact]
    public async Task AScanNeverMeasuresTheComponentStoreAndDeletesNothingByDefaultAsync()
    {
        machine.Installed = true;
        settings.Save(new AppSettings { ScanWeekly = true });

        AutoScanRun run = await runner.RunAsync(AutoScanTrigger.Weekly, TestContext.Current.CancellationToken);

        Assert.Equal(AutoScanRunResult.Done, run.Result);
        Assert.Equal(1, engine.ScanCount);
        Assert.Equal(0, engine.MeasureCount);
        Assert.Empty(engine.Cleaned);
        Assert.False(run.Summary!.Cleaned);
        Assert.Equal(run.Summary, summaries.Load());
        Assert.Equal("Bastion found 12.4 GB you can clean", AutoScanNotificationText.Title(run.Summary));
        Assert.Equal("9.8 GB is safe to clean. 2.6 GB needs your review. Nothing was deleted.", AutoScanNotificationText.Body(run.Summary));
    }

    [Fact]
    public async Task CleaningAutomaticallyUsesTheCleanNowPathWithoutTheComponentStoreAsync()
    {
        machine.Installed = true;
        settings.Save(new AppSettings { ScanAtSignIn = true, CleanSafeItemsAutomatically = true });

        AutoScanRun run = await runner.RunAsync(AutoScanTrigger.SignIn, TestContext.Current.CancellationToken);

        Assert.Same(engine.NextScan, Assert.Single(engine.Cleaned));
        Assert.Null(Assert.Single(engine.ComponentStoreChoices));
        Assert.Equal(0, engine.MeasureCount);
        Assert.Equal("Bastion cleaned 9.8 GB", AutoScanNotificationText.Title(run.Summary!));
    }

    [Fact]
    public async Task ATurnedOffScanDoesNothingAsync()
    {
        machine.Installed = true;
        settings.Save(new AppSettings { ScanAtSignIn = true });

        AutoScanRun run = await runner.RunAsync(AutoScanTrigger.Weekly, TestContext.Current.CancellationToken);

        Assert.Equal(AutoScanRunResult.TurnedOff, run.Result);
        Assert.Equal(0, engine.ScanCount);
    }

    [Fact]
    public async Task AtSignInTheDeleteAtRestartQueueIsWorkedThroughAsync()
    {
        machine.Installed = true;
        const string report = @"C:\Users\alex\Documents\Quarterly report.docx";
        machine.FinalPaths[report] = report;
        Assert.Equal(UnlockActionResult.Done, unlockManager.DeleteAtRestart(report).Result);
        settings.Save(new AppSettings { ScanAtSignIn = true });

        AutoScanRun run = await runner.RunAsync(AutoScanTrigger.SignIn, TestContext.Current.CancellationToken);

        Assert.Equal(1, run.Summary!.DeletedAtSignIn);
        Assert.Equal([report], machine.Deleted);
    }

    [Fact]
    public async Task ADeleteAtRestartHappensWithSignInScansOffAndItsTaskGoesAfterwardsAsync()
    {
        machine.Installed = true;
        const string report = @"C:\Users\alex\Documents\Quarterly report.docx";
        machine.FinalPaths[report] = report;
        Assert.Equal(UnlockActionResult.Done, unlockManager.DeleteAtRestart(report).Result);
        Assert.Contains(AutoScanTrigger.SignIn, scheduler.Registered);

        AutoScanRun run = await runner.RunAsync(AutoScanTrigger.SignIn, TestContext.Current.CancellationToken);

        Assert.Equal(AutoScanRunResult.TurnedOff, run.Result);
        Assert.Equal([report], machine.Deleted);
        Assert.Equal(0, engine.ScanCount);
        Assert.DoesNotContain(AutoScanTrigger.SignIn, scheduler.Registered);
    }

    [Fact]
    public async Task TurningSignInScansOffKeepsTheTaskWhileADeleteIsQueuedAsync()
    {
        machine.Installed = true;
        const string report = @"C:\Users\alex\Documents\Quarterly report.docx";
        machine.FinalPaths[report] = report;
        Assert.Equal(AutoScanSaveResult.Saved, manager.Save(new AutoScanSettings(true, false, false)));
        Assert.Equal(UnlockActionResult.Done, unlockManager.DeleteAtRestart(report).Result);

        Assert.Equal(AutoScanSaveResult.Saved, manager.Save(new AutoScanSettings(false, false, false)));

        Assert.Equal(new AutoScanSettings(false, false, false), manager.Read());
        Assert.Contains(AutoScanTrigger.SignIn, scheduler.Registered);
        await runner.RunAsync(AutoScanTrigger.SignIn, TestContext.Current.CancellationToken);
        Assert.Equal([report], machine.Deleted);
        Assert.DoesNotContain(AutoScanTrigger.SignIn, scheduler.Registered);
    }

    [Fact]
    public void TheNotificationOpensBastionThroughItsOwnLinkAndEscapesItsText()
    {
        AutoScanSummary summary = new AutoScanSummary { SafeBytes = 1L << 30, ResetTweakCount = 3 };

        XDocument toast = XDocument.Parse(ToastNotifier.BuildXml(summary));

        Assert.Equal("bastion-tweaker:open", toast.Root!.Attribute("launch")!.Value);
        Assert.Equal("Open", toast.Descendants("action").Single().Attribute("content")!.Value);
        Assert.Equal(["Bastion found 1 GB you can clean", "1 GB is safe to clean. Nothing was deleted. 3 tweaks were reset by Windows."], toast.Descendants("text").Select(text => text.Value));
    }
    #endregion

    #region Interface Implementations
    void IDisposable.Dispose()
    {
        tweaks.Dispose();
    }
    #endregion

    #region Static Methods
    private static CleanScanResult Scan(long safeBytes, long reviewBytes)
    {
        StorageFinding review = new StorageFinding { Category = StorageCategory.AndroidEmulator, Path = @"C:\Users\alex\.android\avd", SizeOnDisk = reviewBytes, Safety = StorageSafety.Review, ExplanationKey = "Explain", Action = StorageAction.Delete };
        CleanPlanItem item = new CleanPlanItem { Path = @"C:\Users\alex\AppData\Local\Temp\contoso", Category = StorageCategory.TemporaryFiles, Kind = CleanItemKind.TemporaryEntry, SizeOnDisk = safeBytes, AllowedRoot = @"C:\Users\alex\AppData\Local\Temp", ResolvedAllowedRoot = @"C:\Users\alex\AppData\Local\Temp" };
        return new CleanScanResult
        {
            Request = new StorageScanRequest(),
            Report = new StorageScanReport { Findings = [review] },
            Plan = new CleanPlan { Id = "plan", Items = [item], TotalSizeOnDisk = safeBytes }
        };
    }
    #endregion
}
