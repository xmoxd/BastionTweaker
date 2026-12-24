using Bastion.Background.Enums;
using Bastion.Core.Enums;
using Bastion.Core.Interfaces;
using Bastion.Core.Models;
using Bastion.Core.Services;
using Bastion.Windows.AutoScan;
using Bastion.Windows.Install;
using Bastion.Windows.Processes;
using Bastion.Windows.Subscriptions;

namespace Bastion.Background;

/// <summary>
/// What the scheduled tasks run. "sign-in" and "weekly" run elevated (the tasks' principal
/// gives them administrator rights) and do the scan; then they start "notify" with the
/// signed-in user's own rights, because notifications and the user's reminders belong to
/// that user. "notify" shows a scan finished in the last few minutes.
/// "game-watch" runs game sessions for the whole sign-in while Automatic mode is on (see
/// <see cref="GameWatchCommand"/>).
///
/// Everything runs only from the installed folder. Nothing on the command line but the
/// command word is read, and every list it reads is checked as untrusted input by the
/// store that reads it.
/// </summary>
public sealed class BackgroundApplication
{
    #region Static Fields
    private static readonly TimeSpan freshScan = TimeSpan.FromMinutes(15);
    #endregion

    #region Fields
    private readonly AutoScanRunner runner;
    private readonly IInstallLocation installLocation;
    private readonly UserRightsLauncher launcher;
    private readonly IAutoScanSummaryStore summaries;
    private readonly TimeProvider timeProvider;
    private readonly ReminderNotifier reminders;
    private readonly GameWatchCommand gameWatch;
    #endregion

    public BackgroundApplication(AutoScanRunner runner, IInstallLocation installLocation, UserRightsLauncher launcher, IAutoScanSummaryStore summaries, TimeProvider timeProvider, ReminderNotifier reminders, GameWatchCommand gameWatch)
    {
        this.gameWatch = gameWatch;
        this.reminders = reminders;
        this.runner = runner;
        this.installLocation = installLocation;
        this.launcher = launcher;
        this.summaries = summaries;
        this.timeProvider = timeProvider;
    }

    #region Public Methods
    public async Task<BackgroundExitCode> RunAsync(BackgroundCommand command, CancellationToken cancellationToken)
    {
        if (!installLocation.IsRunningInstalled())
            return BackgroundExitCode.NotInstalled;

        if (command == BackgroundCommand.Notify)
        {
            Notify();
            return BackgroundExitCode.Success;
        }

        if (command == BackgroundCommand.GameWatch)
            return gameWatch.Run(cancellationToken);

        AutoScanTrigger trigger = command == BackgroundCommand.SignIn ? AutoScanTrigger.SignIn : AutoScanTrigger.Weekly;
        AutoScanRun run = await runner.RunAsync(trigger, cancellationToken);

        if (run.Result == AutoScanRunResult.NotInstalled)
            return BackgroundExitCode.NotInstalled;

        // Reminders are shown at every sign-in, scan or not.
        if (command == BackgroundCommand.SignIn || run.Summary != null)
            StartNotify(run.Summary);

        return BackgroundExitCode.Success;
    }
    #endregion

    #region Private Methods
    private void Notify()
    {
        AutoScanSummary? summary = summaries.Load();

        if (summary != null && IsFresh(summary, timeProvider.GetUtcNow()))
            ToastNotifier.Show(summary);

        try
        {
            reminders.ShowDue();
        }
        catch (IOException)
        {
            // The reminder files are unreadable for now; the next sign-in tries again.
        }
        catch (InvalidOperationException)
        {
        }
        catch (UnauthorizedAccessException)
        {
        }
    }

    private void StartNotify(AutoScanSummary? summary)
    {
        try
        {
            launcher.Start(Path.Join(installLocation.InstalledFolder, InstallLocation.BackgroundFileName), BackgroundCommandLine.Notify);
        }
        catch (UserRightsUnavailableException)
        {
            if (summary != null)
                ToastNotifier.Show(summary);
        }
    }
    #endregion

    #region Static Methods
    /// <summary>
    /// True when the summary is from a scan that has just finished, so turning the scan off
    /// never brings back an old result at the next sign-in.
    /// </summary>
    public static bool IsFresh(AutoScanSummary summary, DateTimeOffset now)
    {
        TimeSpan age = now - summary.FinishedAt;
        return age >= TimeSpan.Zero && age <= freshScan;
    }
    #endregion
}
