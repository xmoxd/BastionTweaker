using Bastion.Background.Enums;
using Bastion.Core.Enums;
using Bastion.Core.Interfaces;
using Bastion.Core.Models;
using Bastion.Windows.Hosting;
using Bastion.Windows.Settings;

namespace Bastion.Background;

/// <summary>
/// "game-watch": runs game sessions for the whole sign-in while Automatic mode is on.
///
/// Flow: stop at once unless Automatic is on; take the session lock (waiting while the app
/// lets go of it), which also repairs an interrupted session; then sleep until Windows
/// reports that the settings file changed. A change reads the game list again; leaving
/// Automatic puts everything back and ends the program. Nothing is polled: the foreground
/// watcher and the settings file both wake it with events.
/// </summary>
public sealed class GameWatchCommand
{
    #region Fields
    private readonly IGameSessionHost host;
    private readonly ISettingsStore settingsStore;
    private readonly IAppDataFolder appData;
    private readonly IAutoScanScheduler scheduler;
    #endregion

    public GameWatchCommand(IGameSessionHost host, ISettingsStore settingsStore, IAppDataFolder appData, IAutoScanScheduler scheduler)
    {
        this.host = host;
        this.settingsStore = settingsStore;
        this.appData = appData;
        this.scheduler = scheduler;
    }

    #region Public Methods
    public BackgroundExitCode Run(CancellationToken cancellationToken)
    {
        if (!IsAutomatic())
        {
            RemoveTask();
            return BackgroundExitCode.Success;
        }

        using SemaphoreSlim changed = new SemaphoreSlim(0);
        using DataFileSignal signal = new DataFileSignal(appData.GetFolder(SettingsStore.FolderName), SettingsStore.FileName);
        signal.Changed += (sender, e) => changed.Release();

        if (!host.StartSessions(true))
            return BackgroundExitCode.Failed;

        try
        {
            while (true)
            {
                changed.Wait(cancellationToken);
                if (!IsAutomatic())
                    break;
                host.Refresh();
            }
        }
        catch (OperationCanceledException)
        {
            // Asked to stop: everything is put back below.
        }
        finally
        {
            host.StopSessions();
        }

        return BackgroundExitCode.Success;
    }
    #endregion

    #region Private Methods
    /// <summary>
    /// Settings that cannot be read count as sessions turned off, so whatever a session
    /// changed is put back; the app sets the file aside when it next starts.
    /// </summary>
    private bool IsAutomatic()
    {
        try
        {
            return settingsStore.Load().Gaming.Mode == GameSessionMode.Automatic;
        }
        catch (InvalidDataException)
        {
            return false;
        }
    }

    private void RemoveTask()
    {
        try
        {
            scheduler.Remove(AutoScanTrigger.GameWatch);
        }
        catch (InvalidOperationException)
        {
        }
        catch (UnauthorizedAccessException)
        {
        }
    }
    #endregion
}
