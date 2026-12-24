using Bastion.Core.Models;

namespace Bastion.Core.Services;

/// <summary>
/// Takes a health snapshot shortly after each clean, tweak, startup or service change.
///
/// Changes of the same kind that arrive within the wait share one snapshot, so resetting
/// several tweaks or turning off a few startup apps in a row gives one snapshot that counts
/// them; a change of another kind first takes the snapshot still waiting. With no wait the
/// snapshot is taken at once, which suits the command line, whose process ends soon after.
/// Reports are ignored until <see cref="Start"/> or <see cref="Listen"/>, so the app can make its sample changes
/// first. When a snapshot is taken while the PC is busy, its idle memory is filled in once
/// the PC has been quiet for a minute; when it is taken before Windows wrote the record of
/// its start, the start-up time is filled in once the record is there. Both are checked
/// once a minute until then.
/// </summary>
public sealed class HealthSnapshotScheduler : IDisposable
{
    #region Static Fields
    private static readonly TimeSpan idleCheckInterval = TimeSpan.FromMinutes(1);
    #endregion

    #region Fields
    private readonly HealthRecorder recorder;
    private readonly TimeProvider timeProvider;
    private readonly TimeSpan delay;
    private readonly object syncLock = new object();
    private HealthCause? pending;
    private ITimer? pendingTimer;
    private ITimer? idleTimer;
    private bool isStarted;
    private bool isDisposed;
    #endregion

    #region Properties
    public bool IsStarted
    {
        get
        {
            return isStarted;
        }
    }
    #endregion

    #region Events
    /// <summary>
    /// Raised on a worker thread after each snapshot is kept or changed.
    /// </summary>
    public event EventHandler? SnapshotsChanged;
    #endregion

    public HealthSnapshotScheduler(HealthRecorder recorder, TimeProvider timeProvider, TimeSpan delay)
    {
        this.recorder = recorder;
        this.timeProvider = timeProvider;
        this.delay = delay;
    }

    #region Public Methods
    /// <summary>
    /// Starts listening for changes, and takes the first snapshot or the one after a restart
    /// when either is due.
    /// </summary>
    public void Start()
    {
        if (!Listen())
            return;

        HealthSnapshot? taken = Run(recorder.TakeFirstOrRestart);
        if (taken != null)
            Kept(taken);
    }

    /// <summary>
    /// Starts listening for changes without taking any other snapshot, for the command line.
    /// Returns false when it was listening already.
    /// </summary>
    public bool Listen()
    {
        lock (syncLock)
        {
            if (isStarted || isDisposed)
                return false;
            isStarted = true;
            return true;
        }
    }

    public void Report(HealthCause cause)
    {
        HealthCause? due = null;
        lock (syncLock)
        {
            if (!isStarted || isDisposed)
                return;

            if (pending != null && pending.Trigger != cause.Trigger)
            {
                due = pending;
                pending = null;
            }

            pending = pending == null ? cause : pending.Merge(cause);
            if (delay > TimeSpan.Zero)
            {
                pendingTimer ??= timeProvider.CreateTimer(OnPendingDue, null, Timeout.InfiniteTimeSpan, Timeout.InfiniteTimeSpan);
                pendingTimer.Change(delay, Timeout.InfiniteTimeSpan);
            }
        }

        if (due != null)
            TakeNow(due);
        if (delay <= TimeSpan.Zero)
            Flush();
    }

    /// <summary>
    /// Takes the snapshot still waiting, if any, now.
    /// </summary>
    public void Flush()
    {
        HealthCause? due;
        lock (syncLock)
        {
            due = pending;
            pending = null;
            pendingTimer?.Change(Timeout.InfiniteTimeSpan, Timeout.InfiniteTimeSpan);
        }

        if (due != null)
            TakeNow(due);
    }

    /// <summary>
    /// Fills in the idle memory of the latest snapshot when the PC is quiet now, and the
    /// start-up time once Windows has written its record; stops the minute checks once
    /// neither is missing.
    /// </summary>
    public void FillMissing()
    {
        bool filledMemory = Run(recorder.TryFillIdleMemory);
        bool filledStartup = Run(recorder.TryFillStartup);
        bool filled = filledMemory || filledStartup;
        IReadOnlyList<HealthSnapshot> snapshots = Run(recorder.ReadAll) ?? [];
        bool waiting = (snapshots.Count > 0 && snapshots[snapshots.Count - 1].IdleMemoryBytes == null) || Run(recorder.IsWaitingForStartup);
        lock (syncLock)
        {
            if (!waiting || isDisposed)
            {
                idleTimer?.Dispose();
                idleTimer = null;
            }
        }

        if (filled)
            SnapshotsChanged?.Invoke(this, EventArgs.Empty);
    }

    public void Dispose()
    {
        lock (syncLock)
        {
            isDisposed = true;
            pendingTimer?.Dispose();
            pendingTimer = null;
            idleTimer?.Dispose();
            idleTimer = null;
            pending = null;
        }
    }
    #endregion

    #region Private Methods
    private void TakeNow(HealthCause cause)
    {
        HealthSnapshot? taken = Run(() => recorder.Take(cause));
        if (taken != null)
            Kept(taken);
    }

    private void Kept(HealthSnapshot snapshot)
    {
        if ((snapshot.IdleMemoryBytes == null || Run(recorder.IsWaitingForStartup)) && delay > TimeSpan.Zero)
        {
            lock (syncLock)
            {
                if (!isDisposed)
                    idleTimer ??= timeProvider.CreateTimer(OnIdleCheck, null, idleCheckInterval, idleCheckInterval);
            }
        }

        SnapshotsChanged?.Invoke(this, EventArgs.Empty);
    }
    #endregion

    #region Event Handlers
    private void OnPendingDue(object? state)
    {
        Flush();
    }

    private void OnIdleCheck(object? state)
    {
        FillMissing();
    }
    #endregion

    #region Static Methods
    /// <summary>
    /// Runs a read or a save of the snapshots; a snapshot that cannot be kept is skipped
    /// rather than failing the change that asked for it.
    /// </summary>
    private static T? Run<T>(Func<T> action)
    {
        try
        {
            return action();
        }
        catch (Exception exception) when (exception is IOException || exception is UnauthorizedAccessException || exception is InvalidOperationException)
        {
            return default;
        }
    }
    #endregion
}
