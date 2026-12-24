using Bastion.Core.Enums;
using Bastion.Core.Interfaces;
using Bastion.Core.Models;

namespace Bastion.Core.Services;

/// <summary>
/// Saves the game session choices and keeps the app and the sign-in task in step with them.
///
/// On: the app runs sessions while it is open. Automatic: the "Game sessions" task starts
/// Bastion.Background's watcher at sign-in, and is started now; like the scan tasks it is
/// created only from the installed copy whose files match this build. Off: nothing runs.
/// Whatever the mode, an interrupted session is repaired when the app starts.
/// </summary>
public sealed class GameSessionModeManager
{
    #region Fields
    private readonly ISettingsStore settingsStore;
    private readonly IAutoScanScheduler scheduler;
    private readonly IInstallLocation installLocation;
    private readonly IGameSessionHost host;
    #endregion

    public GameSessionModeManager(ISettingsStore settingsStore, IAutoScanScheduler scheduler, IInstallLocation installLocation, IGameSessionHost host)
    {
        this.settingsStore = settingsStore;
        this.scheduler = scheduler;
        this.installLocation = installLocation;
        this.host = host;
    }

    #region Properties
    public IGameSessionHost Host
    {
        get
        {
            return host;
        }
    }
    #endregion

    #region Public Methods
    public GameSessionSettings Read()
    {
        return settingsStore.Load().Gaming;
    }

    /// <summary>
    /// True when Automatic mode can be chosen from this copy of Bastion.
    /// </summary>
    public bool CanUseAutomatic()
    {
        return installLocation.IsRunningInstalled();
    }

    /// <summary>
    /// Called once when the app starts, on the thread that will stop it.
    /// </summary>
    public void StartForApp()
    {
        GameSessionSettings gaming = Read();

        if (gaming.Mode == GameSessionMode.On)
        {
            host.StartSessions(false);
            return;
        }

        host.RepairNow();
        if (gaming.Mode != GameSessionMode.Automatic || !installLocation.IsRunningInstalled())
            return;

        try
        {
            StartWatcherTask();
        }
        catch (InvalidOperationException)
        {
            // The task could not be started now; it starts at the next sign-in.
        }
        catch (UnauthorizedAccessException)
        {
        }
    }

    public AutoScanSaveResult Save(GameSessionSettings gaming)
    {
        GameSessionMode previous = Read().Mode;

        if (gaming.Mode == GameSessionMode.Automatic && previous != GameSessionMode.Automatic)
        {
            if (!installLocation.IsRunningInstalled())
                return AutoScanSaveResult.NeedsInstall;

            if (installLocation.FindAgentProblem() != null)
                return AutoScanSaveResult.AgentNotVerified;
        }

        // The app lets go of sessions before the background watcher takes them, so the two
        // never run at once.
        if (gaming.Mode != GameSessionMode.On)
            host.StopSessions();

        settingsStore.Save(settingsStore.Load() with { Gaming = gaming });

        try
        {
            if (gaming.Mode == GameSessionMode.Automatic)
                StartWatcherTask();
            else if (previous == GameSessionMode.Automatic)
                scheduler.Remove(AutoScanTrigger.GameWatch);
        }
        catch (InvalidOperationException)
        {
            return AutoScanSaveResult.Failed;
        }
        catch (UnauthorizedAccessException)
        {
            return AutoScanSaveResult.Failed;
        }

        if (gaming.Mode == GameSessionMode.On)
        {
            if (host.IsRunning)
            {
                host.Refresh();
            }
            else
            {
                host.StartSessions(false);
            }
        }

        return AutoScanSaveResult.Saved;
    }
    #endregion

    #region Private Methods
    private void StartWatcherTask()
    {
        if (!scheduler.IsRegistered(AutoScanTrigger.GameWatch))
            scheduler.Register(AutoScanTrigger.GameWatch);

        // The task never runs twice at once, so this only starts a watcher that is not running.
        scheduler.RunNow(AutoScanTrigger.GameWatch);
    }
    #endregion
}
