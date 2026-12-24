using Bastion.Core.Enums;
using Bastion.Core.Interfaces;
using Bastion.Core.Models;

namespace Bastion.App.SampleData;

/// <summary>
/// The Health page's sample PC: five snapshots from the first start on 12 November to a clean
/// today at 14:02, each after one of the changes the page lists, and the memory and Windows
/// start record that go with the latest. With --sample-health=first only the first snapshot
/// exists, taken today at 10:15 with no start-up time recorded yet.
/// </summary>
public sealed class SampleHealth : IBootTimeSource, IMachineMemory
{
    #region Constants
    private const string Switch = "--sample-health=";
    private const string FirstOnly = "first";
    private const long Gigabyte = 1L << 30;
    private const double LatestStartupSeconds = 24;
    #endregion

    #region Fields
    private readonly bool isFirstOnly;
    #endregion

    #region Properties
    public long TotalBytes
    {
        get
        {
            return 32 * Gigabyte;
        }
    }

    public long InUseBytes
    {
        get
        {
            return (long)(5.8 * Gigabyte);
        }
    }

    public TimeSpan SinceLastInput
    {
        get
        {
            return TimeSpan.FromMinutes(5);
        }
    }
    #endregion

    public SampleHealth(IReadOnlyList<string> arguments)
    {
        isFirstOnly = arguments.Any(a => string.Equals(a, Switch + FirstOnly, StringComparison.OrdinalIgnoreCase));
    }

    #region Public Methods
    /// <summary>
    /// Keeps the sample snapshots, oldest first.
    /// </summary>
    public void Seed(IHealthSnapshotStore store, DateTimeOffset now)
    {
        DateTimeOffset today = new DateTimeOffset(now.ToLocalTime().Date, now.ToLocalTime().Offset);
        if (isFirstOnly)
        {
            store.Save(Snapshot(HealthTrigger.FirstRun, null, today.AddHours(10).AddMinutes(15), null, 231, 7.4, 17, 148));
            return;
        }

        store.Save(Snapshot(HealthTrigger.FirstRun, null, today.AddDays(-39).AddHours(10).AddMinutes(15), 41, 231, 7.4, 17, 148));
        store.Save(Snapshot(HealthTrigger.Service, new HealthCause { Trigger = HealthTrigger.Service, Subject = "Fax", StartType = ServiceStartType.Manual }, today.AddDays(-12).AddHours(18).AddMinutes(31), 36, 219, 7.1, 16, 152));
        store.Save(Snapshot(HealthTrigger.Startup, new HealthCause { Trigger = HealthTrigger.Startup, Count = 2, TurnedOn = false }, today.AddDays(-6).AddHours(20).AddMinutes(12), 33, 205, 6.6, 14, 161));
        store.Save(Snapshot(HealthTrigger.Tweak, new HealthCause { Trigger = HealthTrigger.Tweak, Subject = "annoyances.web-results-in-search", TurnedOn = true }, today.AddDays(-3).AddHours(9).AddMinutes(40), 29, 197, 6.2, 12, 167));
        store.Save(Snapshot(HealthTrigger.Clean, new HealthCause { Trigger = HealthTrigger.Clean, BytesFreed = (long)(46.8 * Gigabyte) }, today.AddHours(14).AddMinutes(2), LatestStartupSeconds, 186, 5.8, 9, 214));
    }
    #endregion

    #region Interface Implementations
    /// <summary>
    /// The start the latest snapshot already carries, so opening the sample takes no
    /// snapshot of its own; none yet in the first-snapshot state.
    /// </summary>
    public BootRecord? ReadLatest()
    {
        if (isFirstOnly)
            return null;
        DateTimeOffset now = DateTimeOffset.Now;
        DateTimeOffset today = new DateTimeOffset(now.Date, now.Offset);
        return new BootRecord { Duration = TimeSpan.FromSeconds(LatestStartupSeconds), RecordedAt = BootOf(today.AddHours(14).AddMinutes(2)) };
    }

    /// <summary>
    /// The start the latest snapshot was taken in, for the same reason.
    /// </summary>
    public DateTimeOffset ReadStartedAt()
    {
        DateTimeOffset now = DateTimeOffset.Now;
        DateTimeOffset today = new DateTimeOffset(now.Date, now.Offset);
        return BootOf(isFirstOnly ? today.AddHours(10).AddMinutes(15) : today.AddHours(14).AddMinutes(2));
    }
    #endregion

    #region Static Methods
    private static HealthSnapshot Snapshot(HealthTrigger trigger, HealthCause? cause, DateTimeOffset takenAt, double? startupSeconds, int processes, double? idleGigabytes, int startupApps, int freeGigabytes)
    {
        return new HealthSnapshot
        {
            Id = Guid.NewGuid().ToString("N"),
            TakenAt = takenAt,
            Trigger = trigger,
            Cause = cause,
            StartupSeconds = startupSeconds,
            BootRecordedAt = startupSeconds == null ? null : BootOf(takenAt),
            WindowsStartedAt = BootOf(takenAt),
            ProcessCount = processes,
            IdleMemoryBytes = idleGigabytes == null ? null : (long)(idleGigabytes.Value * Gigabyte),
            TotalMemoryBytes = 32 * Gigabyte,
            StartupAppsOn = startupApps,
            SystemDrive = @"C:\",
            FreeSpaceBytes = freeGigabytes * Gigabyte,
            TotalSpaceBytes = 953 * Gigabyte
        };
    }

    /// <summary>
    /// Each sample snapshot follows its own Windows start, recorded an hour before it.
    /// </summary>
    private static DateTimeOffset BootOf(DateTimeOffset takenAt)
    {
        return takenAt.AddHours(-1);
    }
    #endregion
}
