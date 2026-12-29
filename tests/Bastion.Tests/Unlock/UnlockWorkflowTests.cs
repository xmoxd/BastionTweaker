using Bastion.Core.Enums;
using Bastion.Core.Models;
using Bastion.Core.Services;
using Bastion.Tests.Doubles;
using Bastion.Tests.Fixtures;
using Bastion.Windows.Services;
using Bastion.Windows.Unlock;

namespace Bastion.Tests.Unlock;

/// <summary>
/// Unlock against fakes: listing holders, the refusal list for paths (judged on the final
/// path, rule 7) and for processes (judged again at the moment of the action, rule 6),
/// services stopped through the service manager, deleting, and deleting at the next sign-in
/// through Bastion's own queue (rule 8).
/// </summary>
public sealed class UnlockWorkflowTests : IDisposable
{
    #region Constants
    private const string Video = @"C:\Users\alex\Videos\Fabrikam launch.mp4";
    private const string SyncName = "FabrikamSync";
    #endregion

    #region Fields
    private readonly TemporaryFolder folder = new TemporaryFolder();
    private readonly FakeUnlockMachine machine = new FakeUnlockMachine();
    private readonly FakeAutoScanScheduler scheduler = new FakeAutoScanScheduler();
    private readonly FakeServiceHost serviceHost;
    private readonly FixedTimeProvider clock = new FixedTimeProvider(new DateTimeOffset(2026, 12, 18, 10, 0, 0, TimeSpan.Zero));
    private readonly PendingDeleteStore pending;
    private readonly UnlockJournal journal;
    private readonly UnlockManager manager;
    #endregion

    public UnlockWorkflowTests()
    {
        FixedAppDataFolder appData = new FixedAppDataFolder(folder.Root);
        serviceHost = new FakeServiceHost(new ServiceInfo { Name = SyncName, DisplayName = "Fabrikam Sync Service", StartType = ServiceStartType.Automatic, State = ServiceState.Running }, new ServiceInfo { Name = "WSearch", DisplayName = "Windows Search", StartType = ServiceStartType.Automatic, State = ServiceState.Running, IsWindowsService = true });
        pending = new PendingDeleteStore(appData, TestResets.SetAside());
        journal = new UnlockJournal(appData, TestResets.SetAside());
        UnlockLocations locations = new UnlockLocations
        {
            WindowsDirectory = @"C:\Windows",
            ProgramFilesFolders = [@"C:\Program Files", @"C:\Program Files (x86)"],
            ProtectedFolders = [new ProtectedFolder { Path = @"C:\ProgramData\Package Cache", ExplanationKey = "Protected" }],
            BastionFolders = [@"C:\ProgramData\Bastion Tweaker", @"C:\Program Files\Bastion Tweaker", @"C:\Users\alex\Downloads\BastionTweaker-win-x64"],
            BastionProcessId = 4242,
            AntivirusFolders = [@"C:\ProgramData\Microsoft\Windows Defender\Platform\4.18.24090.11-0"]
        };
        manager = new UnlockManager(machine, machine, new UnlockPolicy(locations), new ServiceManager(serviceHost, serviceHost, new ServiceJournal(appData, TestResets.SetAside()), clock), pending, journal, machine, scheduler, clock);
        machine.FinalPaths[Video] = Video;
    }

    #region Public Methods
    [Theory]
    [InlineData(@"C:\Windows\System32\drivers\etc\hosts", UnlockRefusalReason.WindowsFolder)]
    [InlineData(@"C:\Windows", UnlockRefusalReason.WindowsFolder)]
    [InlineData(@"C:\Program Files\Contoso\contoso.exe", UnlockRefusalReason.ProgramFiles)]
    [InlineData(@"C:\Program Files (x86)\Fabrikam\Updater", UnlockRefusalReason.ProgramFiles)]
    [InlineData(@"C:\ProgramData\Package Cache\{0D8E3A2C}\setup.exe", UnlockRefusalReason.ProtectedFolder)]
    [InlineData(@"C:\ProgramData\Bastion Tweaker\journal", UnlockRefusalReason.BastionFiles)]
    [InlineData(@"C:\ProgramData", UnlockRefusalReason.ProtectedFolder)]
    [InlineData(@"C:\", UnlockRefusalReason.DriveRoot)]
    [InlineData(@"D:\", UnlockRefusalReason.DriveRoot)]
    public async Task APathInsideAProtectedPlaceIsRefusedBeforeAnythingIsLookedUpAsync(string path, UnlockRefusalReason reason)
    {
        machine.FinalPaths[path] = path;

        using UnlockInspection inspection = await manager.InspectAsync(path, TestContext.Current.CancellationToken);

        Assert.Equal(reason, inspection.Refusal?.Reason);
        Assert.Equal(0, machine.FindCount);
        Assert.Equal(UnlockActionResult.Refused, manager.Delete(path).Result);
        Assert.Empty(machine.Deleted);
    }

    [Fact]
    public async Task ALinkThatLeadsIntoTheWindowsFolderIsRefusedAsync()
    {
        const string link = @"C:\Users\alex\Desktop\drivers";
        machine.FinalPaths[link] = @"C:\Windows\System32\drivers";
        machine.Folders.Add(@"C:\Windows\System32\drivers");

        using UnlockInspection inspection = await manager.InspectAsync(link, TestContext.Current.CancellationToken);

        Assert.Equal(UnlockRefusalReason.WindowsFolder, inspection.Refusal?.Reason);
        Assert.Equal(UnlockActionResult.Refused, manager.Delete(link).Result);
        Assert.Empty(machine.Deleted);
    }

    [Fact]
    public async Task HoldersAreListedAndKeptOpenUntilTheInspectionEndsAsync()
    {
        FakeHeldProcess editor = new FakeHeldProcess();
        FakeHeldProcess sync = new FakeHeldProcess { ProcessId = 2240, Name = "Fabrikam Sync Service", Kind = HolderKind.Service, ServiceName = SyncName, ImagePath = @"C:\Program Files\Fabrikam\Sync\fsync.exe" };
        machine.Holders.AddRange([editor, sync]);

        UnlockInspection inspection = await manager.InspectAsync(Video, TestContext.Current.CancellationToken);

        Assert.Null(inspection.Refusal);
        Assert.Equal([HolderKind.App, HolderKind.Service], inspection.Holders.Select(holder => holder.Kind));
        Assert.False(editor.IsDisposed);

        inspection.Dispose();

        Assert.True(editor.IsDisposed && sync.IsDisposed);
    }

    [Fact]
    public async Task CloseAppAsksTheAppAndEndProcessEndsItAsync()
    {
        FakeHeldProcess editor = new FakeHeldProcess();

        UnlockOutcome closed = await manager.CloseAppAsync(editor, TestContext.Current.CancellationToken);
        clock.Advance(TimeSpan.FromSeconds(1));
        UnlockOutcome ended = await manager.EndProcessAsync(editor, TestContext.Current.CancellationToken);

        Assert.Equal(UnlockActionResult.Done, closed.Result);
        Assert.Equal(UnlockActionResult.Done, ended.Result);
        Assert.Equal(["close", "terminate"], editor.Actions);
        Assert.Equal([UnlockChangeKind.ClosedApp, UnlockChangeKind.EndedProcess], journal.ReadAll().Select(change => change.Kind));
    }

    [Fact]
    public async Task AnAppThatWaitsForTheUserIsReportedStillRunningAsync()
    {
        FakeHeldProcess editor = new FakeHeldProcess { ExitsWhenAsked = false };

        UnlockOutcome closed = await manager.CloseAppAsync(editor, TestContext.Current.CancellationToken);

        Assert.Equal(UnlockActionResult.StillRunning, closed.Result);
        Assert.Empty(journal.ReadAll());
    }

    [Fact]
    public async Task AProcessThatChangedSinceItWasListedIsNeverEndedAsync()
    {
        FakeHeldProcess editor = new FakeHeldProcess();
        machine.Holders.Add(editor);
        using UnlockInspection inspection = await manager.InspectAsync(Video, TestContext.Current.CancellationToken);
        editor.StillSame = false;

        UnlockOutcome ended = await manager.EndProcessAsync(editor, TestContext.Current.CancellationToken);
        UnlockOutcome closed = await manager.CloseAppAsync(editor, TestContext.Current.CancellationToken);

        Assert.Equal((UnlockActionResult.Refused, UnlockRefusalReason.ProcessChanged), (ended.Result, ended.Refusal?.Reason));
        Assert.Equal(UnlockActionResult.Refused, closed.Result);
        Assert.Empty(editor.Actions);
    }

    [Fact]
    public async Task TheProcessChecksRunAgainAtTheMomentOfTheActionAsync()
    {
        FakeHeldProcess editor = new FakeHeldProcess();
        Assert.Null(manager.CheckHolder(editor));
        editor.IsCritical = true;

        UnlockOutcome ended = await manager.EndProcessAsync(editor, TestContext.Current.CancellationToken);

        Assert.Equal(UnlockRefusalReason.CriticalProcess, ended.Refusal?.Reason);
        Assert.Empty(editor.Actions);
    }

    [Theory]
    [InlineData(4242, "Bastion", @"C:\Users\alex\Downloads\BastionTweaker-win-x64\BastionTweaker.exe", UnlockRefusalReason.Bastion)]
    [InlineData(4243, "Bastion", @"C:\Users\alex\Downloads\BastionTweaker-0.6.1-win-x64\Bastion.exe", UnlockRefusalReason.Bastion)]
    [InlineData(5000, "Bastion Agent", @"C:\Program Files\Bastion Tweaker\Bastion.Agent.exe", UnlockRefusalReason.Bastion)]
    [InlineData(5001, "Antimalware Service Executable", @"C:\ProgramData\Microsoft\Windows Defender\Platform\4.18.24090.11-0\MsMpEng.exe", UnlockRefusalReason.Antivirus)]
    [InlineData(5002, "Contoso Antivirus", @"C:\Program Files\Contoso Security\NisSrv.exe", UnlockRefusalReason.Antivirus)]
    [InlineData(5003, "Client Server Runtime Process", @"C:\Windows\System32\csrss.exe", UnlockRefusalReason.CriticalProcess)]
    [InlineData(5004, "Windows Logon", @"C:\Windows\System32\winlogon.exe", UnlockRefusalReason.CriticalProcess)]
    [InlineData(4, "System", null, UnlockRefusalReason.Bastion)]
    public async Task ProcessesWindowsNeedsTheAntivirusAndBastionAreNeverClosedOrEndedAsync(int processId, string name, string? imagePath, UnlockRefusalReason reason)
    {
        FakeHeldProcess holder = new FakeHeldProcess { ProcessId = processId, Name = name, ImagePath = imagePath };

        UnlockOutcome ended = await manager.EndProcessAsync(holder, TestContext.Current.CancellationToken);
        UnlockOutcome closed = await manager.CloseAppAsync(holder, TestContext.Current.CancellationToken);

        Assert.Equal(reason, ended.Refusal?.Reason);
        Assert.Equal(UnlockActionResult.Refused, closed.Result);
        Assert.Empty(holder.Actions);
    }

    [Fact]
    public async Task AServiceIsStoppedThroughTheServiceManagerAndNeverEndedAsync()
    {
        FakeHeldProcess sync = new FakeHeldProcess { ProcessId = 2240, Name = "Fabrikam Sync Service", Kind = HolderKind.Service, ServiceName = SyncName };

        UnlockOutcome ended = await manager.EndProcessAsync(sync, TestContext.Current.CancellationToken);
        UnlockOutcome stopped = await manager.StopServiceAsync(sync, TestContext.Current.CancellationToken);

        Assert.Equal(UnlockActionResult.Refused, ended.Result);
        Assert.Equal(UnlockActionResult.Done, stopped.Result);
        Assert.Empty(sync.Actions);
        Assert.Equal([$"{SyncName} stop"], serviceHost.Calls);
    }

    [Fact]
    public async Task AWindowsServiceIsNeverStoppedAsync()
    {
        FakeHeldProcess search = new FakeHeldProcess { ProcessId = 3100, Name = "Windows Search", Kind = HolderKind.Service, ServiceName = "WSearch", ImagePath = @"C:\Windows\System32\SearchIndexer.exe" };

        UnlockOutcome stopped = await manager.StopServiceAsync(search, TestContext.Current.CancellationToken);

        Assert.Equal(UnlockActionResult.Refused, stopped.Result);
        Assert.Empty(serviceHost.Calls);
    }

    [Fact]
    public void DeletingUsesTheDeleterAndIsJournaled()
    {
        UnlockOutcome deleted = manager.Delete(Video);

        Assert.Equal(UnlockActionResult.Done, deleted.Result);
        Assert.Equal([Video], machine.Deleted);
        Assert.Equal(UnlockChangeKind.Deleted, Assert.Single(journal.ReadAll()).Kind);
    }

    [Fact]
    public void DeletingAtTheNextRestartNeedsBastionInstalled()
    {
        machine.Installed = false;

        UnlockOutcome scheduled = manager.DeleteAtRestart(Video);

        Assert.Equal(UnlockActionResult.Refused, scheduled.Result);
        Assert.False(manager.CanDeleteAtRestart);
        Assert.Empty(pending.ReadAll());
    }

    [Fact]
    public void QueuingADeleteCreatesTheSignInTaskWhenSignInScansAreOff()
    {
        machine.Installed = true;

        Assert.True(manager.CanDeleteAtRestart);
        Assert.Equal(UnlockActionResult.Done, manager.DeleteAtRestart(Video).Result);

        Assert.Contains(AutoScanTrigger.SignIn, scheduler.Registered);
        Assert.Single(pending.ReadAll());
    }

    [Fact]
    public void ACopyOutsideTheInstalledFolderCannotCreateTheSignInTask()
    {
        machine.Installed = true;
        machine.RunningInstalled = false;

        Assert.False(manager.CanDeleteAtRestart);
        Assert.Equal(UnlockActionResult.Refused, manager.DeleteAtRestart(Video).Result);
        Assert.Empty(scheduler.Calls);
        Assert.Empty(pending.ReadAll());

        // Once the installed copy has created the task, any copy may queue.
        scheduler.Registered.Add(AutoScanTrigger.SignIn);
        Assert.True(manager.CanDeleteAtRestart);
        Assert.Equal(UnlockActionResult.Done, manager.DeleteAtRestart(Video).Result);
    }

    [Fact]
    public void AnInstalledAgentThatDoesNotMatchTheBuildGetsNoTaskAndNothingIsQueued()
    {
        machine.Installed = true;
        machine.AgentProblem = "Bastion.Agent.dll does not match this build.";

        Assert.Equal(UnlockActionResult.Failed, manager.DeleteAtRestart(Video).Result);
        Assert.Empty(scheduler.Calls);
        Assert.Empty(pending.ReadAll());
    }

    [Fact]
    public void AQueuedDeleteIsJudgedAgainAtSignInAndAlwaysLeavesTheQueue()
    {
        machine.Installed = true;
        const string report = @"C:\Users\alex\Documents\Fabrikam\Quarterly report.docx";
        machine.FinalPaths[report] = report;

        Assert.Equal(UnlockActionResult.Done, manager.DeleteAtRestart(Video).Result);
        Assert.Equal(UnlockActionResult.Done, manager.DeleteAtRestart(report).Result);
        Assert.Equal(2, pending.ReadAll().Count);

        // Before the next sign-in the report's folder became a link into the Windows folder.
        machine.FinalPaths[report] = @"C:\Windows\System32\config\SAM";
        int deleted = manager.DeletePending();

        Assert.Equal(1, deleted);
        Assert.Equal([Video], machine.Deleted);
        Assert.Empty(pending.ReadAll());
        Assert.Contains(journal.ReadAll(), change => change.Kind == UnlockChangeKind.DeletedAtSignIn && change.Subject == Video);
    }
    #endregion

    #region Interface Implementations
    void IDisposable.Dispose()
    {
        ((IDisposable)folder).Dispose();
    }
    #endregion
}
