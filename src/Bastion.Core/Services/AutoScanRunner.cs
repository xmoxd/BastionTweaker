using Bastion.Core.Enums;
using Bastion.Core.Interfaces;
using Bastion.Core.Models;

namespace Bastion.Core.Services;

/// <summary>
/// One automatic scan, as the scheduled task runs it from the installed agent.
///
/// Flow: refuse unless running from the installed folder; at sign-in, delete what Unlock
/// queued for the next restart (each judged again), even when sign-in scans are off, and
/// then remove the sign-in task if it was there only for that queue; stop when this
/// trigger's scan is off; wait while a game session pauses scans;
/// compare applied tweaks with the machine; scan every category but the component store,
/// which automatic scans never measure or clean; clean the safe items only when "Clean
/// safe items automatically" is on, through the same plan and apply path as Clean now,
/// again without the component store; keep the summary for the notification.
/// </summary>
public sealed class AutoScanRunner
{
    #region Static Fields
    /// <summary>
    /// How long a scan waits for a game session that paused it; the task itself stops
    /// after two hours.
    /// </summary>
    private static readonly TimeSpan maximumPause = TimeSpan.FromMinutes(90);
    #endregion

    #region Fields
    private readonly ICleaningEngine engine;
    private readonly ISettingsStore settingsStore;
    private readonly IInstallLocation installLocation;
    private readonly UnlockManager unlockManager;
    private readonly TweakManager tweakManager;
    private readonly IAutoScanSummaryStore summaryStore;
    private readonly IAutoScanScheduler scheduler;
    private readonly TimeProvider timeProvider;
    private readonly IScanPause scanPause;
    #endregion

    public AutoScanRunner(ICleaningEngine engine, ISettingsStore settingsStore, IInstallLocation installLocation, UnlockManager unlockManager, TweakManager tweakManager, IAutoScanSummaryStore summaryStore, IAutoScanScheduler scheduler, TimeProvider timeProvider, IScanPause scanPause)
    {
        this.scanPause = scanPause;
        this.engine = engine;
        this.settingsStore = settingsStore;
        this.installLocation = installLocation;
        this.unlockManager = unlockManager;
        this.tweakManager = tweakManager;
        this.summaryStore = summaryStore;
        this.scheduler = scheduler;
        this.timeProvider = timeProvider;
    }

    #region Public Methods
    public async Task<AutoScanRun> RunAsync(AutoScanTrigger trigger, CancellationToken cancellationToken)
    {
        if (!installLocation.IsRunningInstalled())
            return new AutoScanRun(AutoScanRunResult.NotInstalled, null);

        AppSettings settings = settingsStore.Load();
        bool turnedOn = trigger == AutoScanTrigger.SignIn ? settings.ScanAtSignIn : settings.ScanWeekly;
        int deleted = trigger == AutoScanTrigger.SignIn ? unlockManager.DeletePending() : 0;

        if (!turnedOn)
        {
            if (trigger == AutoScanTrigger.SignIn && !settings.RemindersAtSignIn)
                RemoveSignInTask();

            return new AutoScanRun(AutoScanRunResult.TurnedOff, null);
        }

        // A game session that pauses Bastion's scans holds this one back until it ends.
        if (scanPause.IsPaused() && !await scanPause.WaitAsync(maximumPause, cancellationToken))
            return new AutoScanRun(AutoScanRunResult.Paused, null);

        IReadOnlyList<TweakStatus> drifted = await tweakManager.FindDriftAsync(cancellationToken);
        CleanScanResult scan = await engine.ScanAsync(null, cancellationToken);
        long reviewBytes = scan.Report.Findings.Where(finding => finding.Safety == StorageSafety.Review).Sum(finding => finding.SizeOnDisk);
        CleanRun? run = null;

        if (settings.CleanSafeItemsAutomatically && scan.Plan.Items.Count > 0)
            run = await engine.CleanAsync(scan, null, CleanSelection.Quick, cancellationToken);

        AutoScanSummary summary = new AutoScanSummary
        {
            Trigger = trigger,
            FinishedAt = timeProvider.GetUtcNow(),
            SafeBytes = scan.Plan.TotalSizeOnDisk,
            ReviewBytes = reviewBytes,
            Cleaned = run != null,
            CleanedBytes = run?.BytesFreed ?? 0,
            ResetTweakCount = drifted.Count,
            DeletedAtSignIn = deleted
        };

        summaryStore.Save(summary);
        return new AutoScanRun(AutoScanRunResult.Done, summary);
    }
    #endregion

    #region Private Methods
    /// <summary>
    /// With sign-in scans off, the task was there only for the delete queue, which is now
    /// empty. A task the run may not remove stays; it finds nothing to do next time.
    /// </summary>
    private void RemoveSignInTask()
    {
        try
        {
            scheduler.Remove(AutoScanTrigger.SignIn);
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
