using Bastion.Core.Interfaces;
using Bastion.Core.Models;
using Bastion.Core.Services;

namespace Bastion.Windows.Gaming;

/// <summary>
/// Runs game sessions in one program at a time: the app while it is open, or the small
/// background program in Automatic mode. A named lock decides which; the one holding it
/// repairs an interrupted session first, then follows the window in front.
///
/// Outside a session nothing runs on a timer: the foreground watcher wakes only on Windows'
/// events. The sampling timer exists only while a session is active.
/// </summary>
public sealed class GameSessionHost : IGameSessionHost, IDisposable
{
    #region Constants
    private const string LockName = @"Local\Bastion.GameSessions";
    #endregion

    #region Fields
    private readonly GameSessionEngine engine;
    private readonly IForegroundWatcher watcher;
    private readonly TimeProvider timeProvider;
    private readonly Lock gate = new Lock();
    private Mutex? sessionLock;
    private ITimer? sampler;
    private bool isRunning;
    #endregion

    #region Properties
    public GameSessionEngine Engine
    {
        get
        {
            return engine;
        }
    }

    public bool IsRunning
    {
        get
        {
            return isRunning;
        }
    }
    #endregion

    #region Events
    /// <summary>
    /// Raised when a session starts, samples or ends, on a background thread.
    /// </summary>
    public event EventHandler? Changed;
    #endregion

    public GameSessionHost(GameSessionEngine engine, IForegroundWatcher watcher, TimeProvider timeProvider)
    {
        this.engine = engine;
        this.watcher = watcher;
        this.timeProvider = timeProvider;
        engine.SessionStarted += OnSessionStarted;
        engine.SessionEnded += OnSessionEnded;
        watcher.Changed += OnForegroundChanged;
    }

    #region Public Methods
    /// <summary>
    /// Takes the session lock and starts following the window in front. With wait, blocks
    /// until another Bastion program lets the lock go. Returns false when the lock is taken.
    /// </summary>
    public bool StartSessions(bool wait)
    {
        lock (gate)
        {
            if (isRunning)
                return true;

            Mutex? mutex = TakeLock(wait);
            if (mutex == null)
                return false;

            sessionLock = mutex;
            engine.Refresh();
            engine.Repair();
            watcher.StartWatching(engine.IsGameProcess);
            isRunning = true;
            return true;
        }
    }

    public int? RepairNow()
    {
        lock (gate)
        {
            if (isRunning)
                return null;

            Mutex? mutex = TakeLock(false);
            if (mutex == null)
                return null;

            try
            {
                return engine.Repair();
            }
            finally
            {
                mutex.ReleaseMutex();
                mutex.Dispose();
            }
        }
    }

    /// <summary>
    /// Reads the settings and game library again.
    /// </summary>
    public void Refresh()
    {
        engine.Refresh();
    }

    /// <summary>
    /// Ends any running session, putting everything back, stops watching and lets the lock go.
    /// Must be called on the thread that started the host.
    /// </summary>
    public void StopSessions()
    {
        lock (gate)
        {
            if (!isRunning)
                return;

            watcher.StopWatching();
            engine.Stop();
            StopSampling();
            sessionLock?.ReleaseMutex();
            sessionLock?.Dispose();
            sessionLock = null;
            isRunning = false;
        }
    }

    public void Dispose()
    {
        StopSessions();
        engine.SessionStarted -= OnSessionStarted;
        engine.SessionEnded -= OnSessionEnded;
        watcher.Changed -= OnForegroundChanged;
    }
    #endregion

    #region Private Methods
    private void StopSampling()
    {
        sampler?.Dispose();
        sampler = null;
    }

    private void Sample(object? state)
    {
        engine.Tick();
        Changed?.Invoke(this, EventArgs.Empty);
    }
    #endregion

    #region Event Handlers
    private void OnForegroundChanged(object? sender, ForegroundWindow window)
    {
        engine.OnForeground(window);
    }

    private void OnSessionStarted(object? sender, ActiveSession session)
    {
        TimeSpan interval = TimeSpan.FromSeconds(GameSessionRules.SampleSeconds);
        sampler?.Dispose();
        sampler = timeProvider.CreateTimer(Sample, null, interval, interval);
        Changed?.Invoke(this, EventArgs.Empty);
    }

    private void OnSessionEnded(object? sender, GameSessionSummary summary)
    {
        StopSampling();
        Changed?.Invoke(this, EventArgs.Empty);
    }
    #endregion

    #region Static Methods
    private static Mutex? TakeLock(bool wait)
    {
        Mutex mutex = new Mutex(false, LockName);
        try
        {
            if (!mutex.WaitOne(wait ? Timeout.Infinite : 0))
            {
                mutex.Dispose();
                return null;
            }
        }
        catch (AbandonedMutexException)
        {
            // The last holder ended without letting go; the lock is now this program's,
            // and the repair puts back what it left.
        }

        return mutex;
    }
    #endregion
}
