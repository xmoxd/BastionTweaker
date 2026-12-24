using Bastion.Core.Enums;
using Bastion.Core.Models;
using Bastion.Core.Services;
using Bastion.Tests.Doubles;

namespace Bastion.Tests.Health;

public sealed class HealthRecorderTests
{
    #region Static Fields
    private static readonly DateTimeOffset now = new DateTimeOffset(2026, 12, 20, 9, 0, 0, TimeSpan.Zero);
    #endregion

    #region Fields
    private readonly MemorySnapshotStore store = new MemorySnapshotStore();
    private readonly FixedBootTimeSource boots = new FixedBootTimeSource();
    private readonly FixedProcessCounter processes = new FixedProcessCounter { Count = 180 };
    private readonly FixedMachineMemory memory = new FixedMachineMemory { TotalBytes = 16L << 30, InUseBytes = 5L << 30, SinceLastInput = TimeSpan.FromMinutes(5) };
    private readonly FixedStartupSource startup = new FixedStartupSource();
    private readonly FixedDriveSummaryProvider drives = new FixedDriveSummaryProvider();
    private readonly FixedTimeProvider clock = new FixedTimeProvider(now);
    #endregion

    public HealthRecorderTests()
    {
        boots.Latest = new BootRecord { Duration = TimeSpan.FromMilliseconds(41234), RecordedAt = now.AddHours(-2) };
        startup.Entries.Add(FixedStartupSource.Entry("Chat", true));
        startup.Entries.Add(FixedStartupSource.Entry("Updater", true));
        startup.Entries.Add(FixedStartupSource.Entry("Old", false));
        drives.Drives.Add(new DriveSummary { RootPath = "D:\\", TotalSize = 1000, FreeSpace = 900 });
        drives.Drives.Add(new DriveSummary { RootPath = "C:\\", TotalSize = 500L << 30, FreeSpace = 120L << 30 });
    }

    #region Public Methods
    [Fact]
    public void ASnapshotRecordsEveryMeasureAndIsKept()
    {
        HealthSnapshot snapshot = CreateRecorder().Take(HealthTrigger.Clean);

        Assert.Equal(HealthTrigger.Clean, snapshot.Trigger);
        Assert.Equal(now, snapshot.TakenAt);
        Assert.Equal(41.2, snapshot.StartupSeconds);
        Assert.Equal(now.AddHours(-2), snapshot.BootRecordedAt);
        Assert.Equal(180, snapshot.ProcessCount);
        Assert.Equal(5L << 30, snapshot.IdleMemoryBytes);
        Assert.Equal(16L << 30, snapshot.TotalMemoryBytes);
        Assert.Equal(2, snapshot.StartupAppsOn);
        Assert.Equal("C:\\", snapshot.SystemDrive);
        Assert.Equal(120L << 30, snapshot.FreeSpaceBytes);
        Assert.Single(store.Snapshots);
    }

    [Fact]
    public void MemoryInUseCountsAsIdleOnlyAfterAQuietMinuteAndIsFilledInLater()
    {
        memory.SinceLastInput = TimeSpan.FromSeconds(20);
        HealthRecorder recorder = CreateRecorder();

        HealthSnapshot snapshot = recorder.Take(HealthTrigger.Tweak);
        Assert.Null(snapshot.IdleMemoryBytes);
        Assert.False(recorder.TryFillIdleMemory());

        memory.SinceLastInput = TimeSpan.FromSeconds(61);
        memory.InUseBytes = 4L << 30;
        Assert.True(recorder.TryFillIdleMemory());
        Assert.Equal(4L << 30, store.Snapshots.Single().IdleMemoryBytes);
        Assert.False(recorder.TryFillIdleMemory());
    }

    [Fact]
    public void AMeasureThatCannotBeReadStaysEmptyWithoutStoppingTheSnapshot()
    {
        boots.Latest = null;
        startup.Fails = true;
        drives.Drives.Clear();

        HealthSnapshot snapshot = CreateRecorder().Take(HealthTrigger.Startup);

        Assert.Null(snapshot.StartupSeconds);
        Assert.Null(snapshot.StartupAppsOn);
        Assert.Null(snapshot.FreeSpaceBytes);
        Assert.Equal(180, snapshot.ProcessCount);
    }

    [Fact]
    public void TheFirstStartTakesTheFirstSnapshotAndANewWindowsStartTakesARestartSnapshot()
    {
        HealthRecorder recorder = CreateRecorder();

        Assert.Equal(HealthTrigger.FirstRun, recorder.TakeFirstOrRestart()?.Trigger);
        Assert.Null(recorder.TakeFirstOrRestart());

        boots.Latest = new BootRecord { Duration = TimeSpan.FromSeconds(35), RecordedAt = now.AddMinutes(30) };
        clock.Advance(TimeSpan.FromHours(1));
        HealthSnapshot? restart = recorder.TakeFirstOrRestart();

        Assert.Equal(HealthTrigger.Restart, restart?.Trigger);
        Assert.Equal(35, restart?.StartupSeconds);
        Assert.Null(recorder.TakeFirstOrRestart());
        Assert.Equal(2, store.Snapshots.Count);
    }

    [Fact]
    public void ARestartIsNoticedBeforeWindowsWritesItsRecordAndTheStartupTimeIsFilledInLater()
    {
        boots.StartedAt = now.AddHours(-3);
        HealthRecorder recorder = CreateRecorder();
        recorder.TakeFirstOrRestart();

        // Windows starts again; Bastion starts before Windows writes the record of this start.
        clock.Advance(TimeSpan.FromDays(1));
        boots.StartedAt = now.AddDays(1).AddMinutes(-1);
        HealthSnapshot? restart = recorder.TakeFirstOrRestart();

        Assert.Equal(HealthTrigger.Restart, restart?.Trigger);
        Assert.Equal(boots.StartedAt, restart?.WindowsStartedAt);
        Assert.Null(restart?.StartupSeconds);
        Assert.True(recorder.IsWaitingForStartup());
        Assert.False(recorder.TryFillStartup());
        Assert.Null(recorder.TakeFirstOrRestart());

        boots.Latest = new BootRecord { Duration = TimeSpan.FromSeconds(28.44), RecordedAt = now.AddDays(1).AddMinutes(1) };
        Assert.True(recorder.TryFillStartup());

        HealthSnapshot filled = store.Snapshots[^1];
        Assert.Equal(28.4, filled.StartupSeconds);
        Assert.Equal(boots.Latest.RecordedAt, filled.BootRecordedAt);
        Assert.Equal(41.2, store.Snapshots[0].StartupSeconds);
        Assert.False(recorder.IsWaitingForStartup());
        Assert.False(recorder.TryFillStartup());
        Assert.Null(recorder.TakeFirstOrRestart());
        Assert.Equal(2, store.Snapshots.Count);
    }

    [Fact]
    public void AChangeMadeBeforeTheRecordOfItsStartGetsTheStartupTimeOfThatStartNotTheOneBefore()
    {
        boots.StartedAt = now.AddMinutes(-2);
        HealthRecorder recorder = CreateRecorder();

        HealthSnapshot snapshot = recorder.Take(HealthTrigger.Startup);

        Assert.Null(snapshot.StartupSeconds);
        Assert.Null(snapshot.BootRecordedAt);
        boots.Latest = new BootRecord { Duration = TimeSpan.FromSeconds(30), RecordedAt = now.AddMinutes(1) };
        Assert.True(recorder.TryFillStartup());
        Assert.Equal(30, store.Snapshots.Single().StartupSeconds);
    }

    [Fact]
    public void TheClockBeingSetRightAfterAStartIsNotARestart()
    {
        boots.StartedAt = now.AddHours(-1);
        HealthRecorder recorder = CreateRecorder();
        recorder.TakeFirstOrRestart();

        boots.StartedAt = now.AddHours(-1).AddSeconds(90);

        Assert.Null(recorder.TakeFirstOrRestart());
        Assert.Single(store.Snapshots);
    }

    [Fact]
    public void BastionStopsWaitingForTheStartupRecordHalfAnHourAfterTheStart()
    {
        boots.StartedAt = now.AddMinutes(-5);
        HealthRecorder recorder = CreateRecorder();
        recorder.Take(HealthTrigger.FirstRun);
        Assert.True(recorder.IsWaitingForStartup());

        clock.Advance(HealthRecorder.StartupRecordWait);

        Assert.False(recorder.IsWaitingForStartup());
    }
    #endregion

    #region Private Methods
    private HealthRecorder CreateRecorder()
    {
        return new HealthRecorder(store, boots, processes, memory, [startup], drives, clock, "C:\\");
    }
    #endregion
}
