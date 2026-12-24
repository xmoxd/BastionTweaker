using Bastion.Background;
using Bastion.Background.Enums;
using Bastion.Core.Enums;
using Bastion.Core.Models;
using Bastion.Core.Services;
using Bastion.Tests.Doubles;
using Bastion.Windows.Settings;

namespace Bastion.Tests.Gaming;

/// <summary>
/// Off, On and Automatic: the app runs sessions only in On mode, Automatic uses its own
/// sign-in task created only from the installed copy, the app lets go of sessions before the
/// background watcher takes them, and the watcher sleeps until the settings change.
/// </summary>
public sealed class GameSessionModeTests : IDisposable
{
    #region Fields
    private readonly string root = Path.Join(Path.GetTempPath(), "bastion-mode-" + Guid.NewGuid().ToString("N"));
    private readonly FixedAppDataFolder appData;
    private readonly SettingsStore settings;
    private readonly FakeAutoScanScheduler scheduler = new FakeAutoScanScheduler();
    private readonly FakeUnlockMachine install = new FakeUnlockMachine { Installed = true };
    private readonly RecordingSessionHost host = new RecordingSessionHost();
    private readonly GameSessionModeManager manager;
    #endregion

    public GameSessionModeTests()
    {
        appData = new FixedAppDataFolder(root);
        settings = new SettingsStore(appData, TestResets.SetAside());
        manager = new GameSessionModeManager(settings, scheduler, install, host);
    }

    #region Public Methods
    [Fact]
    public void InOnModeTheAppRunsSessionsAndInOffModeItOnlyRepairs()
    {
        settings.Save(new AppSettings { Gaming = new GameSessionSettings { Mode = GameSessionMode.On } });
        manager.StartForApp();
        Assert.Equal(["start"], host.Calls);

        Assert.Equal(AutoScanSaveResult.Saved, manager.Save(new GameSessionSettings { Mode = GameSessionMode.Off }));
        Assert.False(host.IsRunning);
        Assert.Empty(scheduler.Calls);

        host.Calls.Clear();
        manager.StartForApp();
        Assert.Equal(["repair"], host.Calls);
    }

    [Fact]
    public void AutomaticModeNeedsTheInstalledCopyAndAVerifiedAgent()
    {
        install.RunningInstalled = false;
        Assert.Equal(AutoScanSaveResult.NeedsInstall, manager.Save(new GameSessionSettings { Mode = GameSessionMode.Automatic }));

        install.RunningInstalled = true;
        install.AgentProblem = "Bastion.Background.exe does not match";
        Assert.Equal(AutoScanSaveResult.AgentNotVerified, manager.Save(new GameSessionSettings { Mode = GameSessionMode.Automatic }));

        Assert.Empty(scheduler.Calls);
        Assert.Equal(GameSessionMode.Off, settings.Load().Gaming.Mode);
    }

    [Fact]
    public void TurningAutomaticOnLetsTheAppGoFirstThenCreatesAndStartsTheTask()
    {
        settings.Save(new AppSettings { Gaming = new GameSessionSettings { Mode = GameSessionMode.On } });
        manager.StartForApp();

        Assert.Equal(AutoScanSaveResult.Saved, manager.Save(new GameSessionSettings { Mode = GameSessionMode.Automatic }));

        Assert.Equal(["start", "stop"], host.Calls);
        Assert.Equal(["register GameWatch", "run GameWatch"], scheduler.Calls);
        Assert.Equal(GameSessionMode.Automatic, settings.Load().Gaming.Mode);

        Assert.Equal(AutoScanSaveResult.Saved, manager.Save(new GameSessionSettings { Mode = GameSessionMode.Off }));
        Assert.Equal("remove GameWatch", scheduler.Calls[^1]);
        Assert.DoesNotContain(AutoScanTrigger.GameWatch, scheduler.Registered);
    }

    [Fact]
    public void UninstallingTurnsAutomaticOffAndRemovesTheTask()
    {
        Assert.Equal(AutoScanSaveResult.Saved, manager.Save(new GameSessionSettings { Mode = GameSessionMode.Automatic }));
        AutoScanManager scans = new AutoScanManager(settings, scheduler, install, new Bastion.Windows.Unlock.PendingDeleteStore(appData, TestResets.SetAside()));

        scans.RemoveAll();

        Assert.Equal(GameSessionMode.Off, settings.Load().Gaming.Mode);
        Assert.DoesNotContain(AutoScanTrigger.GameWatch, scheduler.Registered);
    }

    [Fact]
    public void TheWatcherEndsAtOnceWhenAutomaticIsOff()
    {
        GameWatchCommand command = new GameWatchCommand(host, settings, appData, scheduler);

        Assert.Equal(BackgroundExitCode.Success, command.Run(TestContext.Current.CancellationToken));

        Assert.Empty(host.Calls);
        Assert.Equal(["remove GameWatch"], scheduler.Calls);
    }

    [Fact]
    public async Task TheWatcherSleepsUntilTheSettingsChangeAndPutsEverythingBackWhenAutomaticEndsAsync()
    {
        settings.Save(new AppSettings { Gaming = new GameSessionSettings { Mode = GameSessionMode.Automatic } });
        GameWatchCommand command = new GameWatchCommand(host, settings, appData, scheduler);

        Task<BackgroundExitCode> running = Task.Run(() => command.Run(TestContext.Current.CancellationToken), TestContext.Current.CancellationToken);
        await WaitUntilAsync(() => host.IsRunning);

        settings.Save(settings.Load() with { Gaming = new GameSessionSettings { Mode = GameSessionMode.Automatic, AlwaysHoldBack = ["msbuild.exe"] } });
        await WaitUntilAsync(() => Snapshot().Contains("refresh"));
        Assert.False(running.IsCompleted);

        settings.Save(settings.Load() with { Gaming = new GameSessionSettings { Mode = GameSessionMode.Off } });
        BackgroundExitCode exit = await running.WaitAsync(TimeSpan.FromSeconds(10), TestContext.Current.CancellationToken);

        Assert.Equal(BackgroundExitCode.Success, exit);
        Assert.Equal("start waiting", Snapshot()[0]);
        Assert.Equal("stop", Snapshot()[^1]);
        Assert.False(host.IsRunning);
    }
    #endregion

    #region Private Methods
    private List<string> Snapshot()
    {
        lock (host.Calls)
            return host.Calls.ToList();
    }
    #endregion

    #region Static Methods
    private static async Task WaitUntilAsync(Func<bool> condition)
    {
        for (int attempt = 0; attempt < 100 && !condition(); attempt++)
            await Task.Delay(50, TestContext.Current.CancellationToken);
        Assert.True(condition());
    }
    #endregion

    #region Interface Implementations
    public void Dispose()
    {
        if (Directory.Exists(root))
            Directory.Delete(root, true);
    }
    #endregion
}
