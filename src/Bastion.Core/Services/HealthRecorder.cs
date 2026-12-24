using Bastion.Core.Enums;
using Bastion.Core.Interfaces;
using Bastion.Core.Models;

namespace Bastion.Core.Services;

/// <summary>
/// Takes health snapshots and keeps them through the snapshot store.
///
/// A snapshot reads the current Windows start's duration from Windows' own diagnostics
/// record, counts running processes and the startup apps that are on, and reads the system
/// drive's free space. Windows writes its record a little after each start, so a snapshot
/// taken before then has no start-up time and <see cref="TryFillStartup"/> fills it in once
/// the record is there; the start itself is told from the time Windows has been running, so
/// a restart is noticed at once. Memory in use counts as idle memory only after a quiet
/// minute with no keyboard or mouse input; when the PC is busy the value stays empty and
/// <see cref="TryFillIdleMemory"/> fills it in later. A measure that cannot be read stays
/// empty rather than stopping the snapshot.
/// </summary>
public sealed class HealthRecorder
{
    #region Static Fields
    /// <summary>
    /// How long the PC must go without input before memory in use counts as idle.
    /// </summary>
    public static readonly TimeSpan QuietTime = TimeSpan.FromMinutes(1);

    /// <summary>
    /// How far two readings of when Windows started may differ and still be the same start;
    /// the clock can be set right shortly after a start.
    /// </summary>
    public static readonly TimeSpan SameStart = TimeSpan.FromMinutes(2);

    /// <summary>
    /// How long after a start Bastion waits for Windows to write its start-up record.
    /// </summary>
    public static readonly TimeSpan StartupRecordWait = TimeSpan.FromMinutes(30);
    private static readonly object syncLock = new object();
    #endregion

    #region Fields
    private readonly IHealthSnapshotStore store;
    private readonly IBootTimeSource bootTimes;
    private readonly IProcessCounter processCounter;
    private readonly IMachineMemory memory;
    private readonly IEnumerable<IStartupSource> startupSources;
    private readonly IDriveSummaryProvider drives;
    private readonly TimeProvider timeProvider;
    private readonly string systemDrive;
    #endregion

    public HealthRecorder(IHealthSnapshotStore store, IBootTimeSource bootTimes, IProcessCounter processCounter, IMachineMemory memory, IEnumerable<IStartupSource> startupSources, IDriveSummaryProvider drives, TimeProvider timeProvider) : this(store, bootTimes, processCounter, memory, startupSources, drives, timeProvider, Path.GetPathRoot(Environment.SystemDirectory) ?? "C:\\")
    {
    }

    public HealthRecorder(IHealthSnapshotStore store, IBootTimeSource bootTimes, IProcessCounter processCounter, IMachineMemory memory, IEnumerable<IStartupSource> startupSources, IDriveSummaryProvider drives, TimeProvider timeProvider, string systemDrive)
    {
        this.store = store;
        this.bootTimes = bootTimes;
        this.processCounter = processCounter;
        this.memory = memory;
        this.startupSources = startupSources;
        this.drives = drives;
        this.timeProvider = timeProvider;
        this.systemDrive = systemDrive;
    }

    #region Public Methods
    public IReadOnlyList<HealthSnapshot> ReadAll()
    {
        return store.ReadAll();
    }

    public HealthSnapshot Take(HealthTrigger trigger)
    {
        return Take(trigger, null);
    }

    /// <summary>
    /// Takes a snapshot after a change and keeps the change with it.
    /// </summary>
    public HealthSnapshot Take(HealthCause cause)
    {
        return Take(cause.Trigger, cause);
    }

    /// <summary>
    /// Takes the first snapshot when there is none, or a restart snapshot when Windows started
    /// again since the latest snapshot. A start is told from when Windows began running, so it
    /// is noticed before Windows writes its record; a start that does not reset that time, such
    /// as one after fast startup, is told from a record newer than any snapshot carries.
    /// Returns the snapshot taken, or null when none was needed.
    /// </summary>
    public HealthSnapshot? TakeFirstOrRestart()
    {
        IReadOnlyList<HealthSnapshot> snapshots = store.ReadAll();
        if (snapshots.Count == 0)
            return Take(HealthTrigger.FirstRun);

        TryFillStartup();
        snapshots = store.ReadAll();
        DateTimeOffset? started = ReadStartedAt();
        DateTimeOffset? lastStarted = snapshots.Where(s => s.WindowsStartedAt != null).Select(s => s.WindowsStartedAt).Max();
        if (started != null && lastStarted != null && started.Value - lastStarted.Value > SameStart)
            return Take(HealthTrigger.Restart);

        // A record from before the current start is the one the snapshots already know of.
        BootRecord? boot = ReadBoot();
        if (boot == null || (started != null && boot.RecordedAt < started.Value))
            return null;

        DateTimeOffset? lastBoot = snapshots.Where(s => s.BootRecordedAt != null).Select(s => s.BootRecordedAt).Max();
        if (lastBoot != null && boot.RecordedAt <= lastBoot.Value)
            return null;
        return Take(HealthTrigger.Restart);
    }

    /// <summary>
    /// Fills in the start-up time of the snapshots taken in the current Windows start before
    /// Windows wrote its record, once the record is there. Returns true when it filled any in.
    /// </summary>
    public bool TryFillStartup()
    {
        lock (syncLock)
        {
            DateTimeOffset? started = ReadStartedAt();
            BootRecord? boot = ReadBoot();
            if (started == null || boot == null || boot.RecordedAt < started.Value)
                return false;

            bool filled = false;
            foreach (HealthSnapshot snapshot in store.ReadAll().Where(s => s.StartupSeconds == null && IsSameStart(s.WindowsStartedAt, started.Value)))
            {
                snapshot.StartupSeconds = Math.Round(boot.Duration.TotalSeconds, 1);
                snapshot.BootRecordedAt = boot.RecordedAt;
                store.Save(snapshot);
                filled = true;
            }

            return filled;
        }
    }

    /// <summary>
    /// True while the latest snapshot was taken in the current Windows start, has no start-up
    /// time yet, and the start is recent enough for Windows still to write its record.
    /// </summary>
    public bool IsWaitingForStartup()
    {
        IReadOnlyList<HealthSnapshot> snapshots = store.ReadAll();
        DateTimeOffset? started = ReadStartedAt();
        if (snapshots.Count == 0 || started == null)
            return false;

        HealthSnapshot latest = snapshots[snapshots.Count - 1];
        return latest.StartupSeconds == null && IsSameStart(latest.WindowsStartedAt, started.Value) && timeProvider.GetUtcNow() - started.Value < StartupRecordWait;
    }

    /// <summary>
    /// Fills in the idle memory of the latest snapshot that lacks it, when the PC has now been
    /// quiet for a minute. Returns true when it filled one in.
    /// </summary>
    public bool TryFillIdleMemory()
    {
        lock (syncLock)
        {
            IReadOnlyList<HealthSnapshot> snapshots = store.ReadAll();
            if (snapshots.Count == 0)
                return false;

            HealthSnapshot latest = snapshots[snapshots.Count - 1];
            if (latest.IdleMemoryBytes != null)
                return false;

            long? idle = ReadIdleMemory();
            if (idle == null)
                return false;

            latest.IdleMemoryBytes = idle;
            store.Save(latest);
            return true;
        }
    }
    #endregion

    #region Private Methods
    private HealthSnapshot Take(HealthTrigger trigger, HealthCause? cause)
    {
        lock (syncLock)
        {
            DateTimeOffset? started = ReadStartedAt();
            BootRecord? boot = ReadBoot();

            // Until Windows writes the record of this start, the latest record is the one
            // before, whose duration says nothing about this start.
            if (boot != null && started != null && boot.RecordedAt < started.Value)
                boot = null;

            DriveSummary? drive = ReadSystemDrive();
            HealthSnapshot snapshot = new HealthSnapshot
            {
                Id = Guid.NewGuid().ToString("N"),
                TakenAt = timeProvider.GetUtcNow(),
                Trigger = trigger,
                Cause = cause,
                StartupSeconds = boot == null ? null : Math.Round(boot.Duration.TotalSeconds, 1),
                BootRecordedAt = boot?.RecordedAt,
                WindowsStartedAt = started,
                ProcessCount = CountProcesses(),
                IdleMemoryBytes = ReadIdleMemory(),
                TotalMemoryBytes = ReadTotalMemory(),
                StartupAppsOn = CountStartupApps(),
                SystemDrive = drive?.RootPath,
                FreeSpaceBytes = drive?.FreeSpace,
                TotalSpaceBytes = drive?.TotalSize
            };
            store.Save(snapshot);
            return snapshot;
        }
    }

    private BootRecord? ReadBoot()
    {
        try
        {
            return bootTimes.ReadLatest();
        }
        catch (Exception exception) when (IsReadFailure(exception))
        {
            return null;
        }
    }

    private DateTimeOffset? ReadStartedAt()
    {
        try
        {
            return bootTimes.ReadStartedAt();
        }
        catch (Exception exception) when (IsReadFailure(exception))
        {
            return null;
        }
    }

    private int? CountProcesses()
    {
        try
        {
            return processCounter.CountProcesses();
        }
        catch (Exception exception) when (IsReadFailure(exception))
        {
            return null;
        }
    }

    private long? ReadIdleMemory()
    {
        try
        {
            if (memory.SinceLastInput < QuietTime)
                return null;
            return memory.InUseBytes;
        }
        catch (Exception exception) when (IsReadFailure(exception))
        {
            return null;
        }
    }

    private long? ReadTotalMemory()
    {
        try
        {
            return memory.TotalBytes;
        }
        catch (Exception exception) when (IsReadFailure(exception))
        {
            return null;
        }
    }

    private int? CountStartupApps()
    {
        int count = 0;
        bool anyRead = false;
        foreach (IStartupSource source in startupSources)
        {
            try
            {
                count += source.Read().Count(e => e.IsEnabled);
                anyRead = true;
            }
            catch (Exception exception) when (IsReadFailure(exception))
            {
            }
        }

        if (!anyRead)
            return null;
        return count;
    }

    private DriveSummary? ReadSystemDrive()
    {
        try
        {
            return drives.GetDrives().FirstOrDefault(d => string.Equals(d.RootPath, systemDrive, StringComparison.OrdinalIgnoreCase));
        }
        catch (Exception exception) when (IsReadFailure(exception))
        {
            return null;
        }
    }
    #endregion

    #region Static Methods
    private static bool IsSameStart(DateTimeOffset? startedAt, DateTimeOffset started)
    {
        return startedAt != null && (startedAt.Value - started).Duration() <= SameStart;
    }

    private static bool IsReadFailure(Exception exception)
    {
        return exception is IOException || exception is UnauthorizedAccessException || exception is InvalidOperationException || exception is System.ComponentModel.Win32Exception;
    }
    #endregion
}
