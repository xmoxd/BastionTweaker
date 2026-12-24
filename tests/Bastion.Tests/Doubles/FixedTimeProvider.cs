namespace Bastion.Tests.Doubles;

/// <summary>
/// A clock that moves only when a test advances it. Timers run in real time, as code
/// with timeouts expects, unless <see cref="ManualTimers"/> is set: then they fire during
/// <see cref="Advance"/> once their time has come.
/// </summary>
public sealed class FixedTimeProvider : TimeProvider
{
    #region Fields
    private readonly List<ManualTimer> timers = [];
    private DateTimeOffset now;
    #endregion

    public FixedTimeProvider(DateTimeOffset now)
    {
        this.now = now;
    }

    #region Properties
    public bool ManualTimers { get; init; }

    /// <summary>
    /// The manual timers that exist now, so a test can see that nothing waits on a timer.
    /// </summary>
    public int TimerCount
    {
        get
        {
            lock (timers)
                return timers.Count;
        }
    }
    #endregion

    #region Public Methods
    public void Advance(TimeSpan duration)
    {
        now = now.Add(duration);

        while (true)
        {
            ManualTimer? due;

            lock (timers)
                due = timers.Where(timer => timer.DueAt != null && timer.DueAt <= now).OrderBy(timer => timer.DueAt).FirstOrDefault();

            if (due == null)
                return;

            due.Fire();
        }
    }
    #endregion

    #region Override Methods
    public override DateTimeOffset GetUtcNow()
    {
        return now.ToUniversalTime();
    }

    public override ITimer CreateTimer(TimerCallback callback, object? state, TimeSpan dueTime, TimeSpan period)
    {
        if (!ManualTimers)
            return base.CreateTimer(callback, state, dueTime, period);

        ManualTimer timer = new ManualTimer(this, callback, state);
        timer.Change(dueTime, period);

        lock (timers)
            timers.Add(timer);

        return timer;
    }
    #endregion

    private sealed class ManualTimer : ITimer
    {
        private readonly FixedTimeProvider owner;
        private readonly TimerCallback callback;
        private readonly object? state;
        private TimeSpan period = Timeout.InfiniteTimeSpan;

        public ManualTimer(FixedTimeProvider owner, TimerCallback callback, object? state)
        {
            this.owner = owner;
            this.callback = callback;
            this.state = state;
        }

        public DateTimeOffset? DueAt { get; private set; }

        public bool Change(TimeSpan dueTime, TimeSpan period)
        {
            this.period = period;
            DueAt = dueTime == Timeout.InfiniteTimeSpan ? null : owner.now + dueTime;
            return true;
        }

        public void Fire()
        {
            DueAt = period == Timeout.InfiniteTimeSpan || period <= TimeSpan.Zero ? null : DueAt + period;
            callback(state);
        }

        public void Dispose()
        {
            DueAt = null;

            lock (owner.timers)
                owner.timers.Remove(this);
        }

        public ValueTask DisposeAsync()
        {
            Dispose();
            return ValueTask.CompletedTask;
        }
    }
}
