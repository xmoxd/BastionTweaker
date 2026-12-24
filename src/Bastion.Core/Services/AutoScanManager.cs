using Bastion.Core.Enums;
using Bastion.Core.Interfaces;
using Bastion.Core.Models;

namespace Bastion.Core.Services;

/// <summary>
/// Saves the automatic scan choices and keeps the scheduled tasks in step with them.
///
/// A task is created only while Bastion runs from its installed folder and the installed
/// agent matches the build's file list: a task with highest privileges that started a
/// program from a folder a normal process can change would let any program gain
/// administrator rights. Turning scans off always works and removes the tasks, except the
/// sign-in task while Locked files has a delete queued for the next restart.
/// </summary>
public sealed class AutoScanManager
{
    #region Fields
    private readonly ISettingsStore settingsStore;
    private readonly IAutoScanScheduler scheduler;
    private readonly IInstallLocation installLocation;
    private readonly IPendingDeleteStore pendingDeletes;
    #endregion

    public AutoScanManager(ISettingsStore settingsStore, IAutoScanScheduler scheduler, IInstallLocation installLocation, IPendingDeleteStore pendingDeletes)
    {
        this.settingsStore = settingsStore;
        this.scheduler = scheduler;
        this.installLocation = installLocation;
        this.pendingDeletes = pendingDeletes;
    }

    #region Public Methods
    public AutoScanSettings Read()
    {
        AppSettings settings = settingsStore.Load();
        return new AutoScanSettings(settings.ScanAtSignIn, settings.ScanWeekly, settings.CleanSafeItemsAutomatically);
    }

    /// <summary>
    /// True when scans can be turned on from this copy of Bastion.
    /// </summary>
    public bool CanSchedule()
    {
        return installLocation.IsRunningInstalled();
    }

    public AutoScanSaveResult Save(AutoScanSettings choices)
    {
        if (choices.ScanAtSignIn || choices.ScanWeekly)
        {
            if (!installLocation.IsRunningInstalled())
                return AutoScanSaveResult.NeedsInstall;

            if (installLocation.FindAgentProblem() != null)
                return AutoScanSaveResult.AgentNotVerified;
        }

        try
        {
            // A delete queued for the next restart, or reminders to show, still need the
            // sign-in task.
            bool keepSignIn = choices.ScanAtSignIn || settingsStore.Load().RemindersAtSignIn;

            if (keepSignIn || pendingDeletes.ReadAll().Count == 0)
                Apply(AutoScanTrigger.SignIn, keepSignIn);

            Apply(AutoScanTrigger.Weekly, choices.ScanWeekly);
        }
        catch (InvalidOperationException)
        {
            return AutoScanSaveResult.Failed;
        }
        catch (UnauthorizedAccessException)
        {
            return AutoScanSaveResult.Failed;
        }

        settingsStore.Save(settingsStore.Load() with { ScanAtSignIn = choices.ScanAtSignIn, ScanWeekly = choices.ScanWeekly, CleanSafeItemsAutomatically = choices.CleanSafeItems });
        return AutoScanSaveResult.Saved;
    }

    /// <summary>
    /// Writes the tasks that exist again from this build's definition, so after an update
    /// they start the programs this build installed. Only the installed copy can do it.
    /// </summary>
    public void RefreshTasks()
    {
        if (!installLocation.IsRunningInstalled())
            return;

        foreach (AutoScanTrigger trigger in Enum.GetValues<AutoScanTrigger>())
        {
            if (scheduler.IsRegistered(trigger))
                scheduler.Register(trigger);
        }
    }

    /// <summary>
    /// Keeps the sign-in task while there are reminders to show, when Bastion is
    /// installed. Without reminders the task goes unless sign-in scans or a queued delete
    /// still need it.
    /// </summary>
    public void SetReminders(bool any)
    {
        AppSettings settings = settingsStore.Load();

        if (settings.RemindersAtSignIn != any)
            settingsStore.Save(settings with { RemindersAtSignIn = any });

        if (!installLocation.IsRunningInstalled())
            return;

        if (any)
        {
            if (!scheduler.IsRegistered(AutoScanTrigger.SignIn))
                scheduler.Register(AutoScanTrigger.SignIn);
        }
        else if (!settings.ScanAtSignIn && pendingDeletes.ReadAll().Count == 0)
        {
            scheduler.Remove(AutoScanTrigger.SignIn);
        }
    }

    /// <summary>
    /// Removes every task and turns the scans and Automatic game sessions off, as
    /// uninstalling does.
    /// </summary>
    public void RemoveAll()
    {
        scheduler.Remove(AutoScanTrigger.SignIn);
        scheduler.Remove(AutoScanTrigger.Weekly);
        scheduler.Remove(AutoScanTrigger.GameWatch);
        AppSettings settings = settingsStore.Load();
        GameSessionSettings gaming = settings.Gaming.Mode == GameSessionMode.Automatic ? settings.Gaming with { Mode = GameSessionMode.Off } : settings.Gaming;
        settingsStore.Save(settings with { ScanAtSignIn = false, ScanWeekly = false, Gaming = gaming });
    }
    #endregion

    #region Private Methods
    private void Apply(AutoScanTrigger trigger, bool on)
    {
        if (on)
        {
            scheduler.Register(trigger);
        }
        else
        {
            scheduler.Remove(trigger);
        }
    }
    #endregion
}
