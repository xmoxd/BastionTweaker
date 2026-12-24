using Bastion.Core.Enums;
using Bastion.Core.Interfaces;
using Bastion.Core.Models;
using Bastion.Core.Services;
using Bastion.Tests.Doubles;
using Bastion.Tests.Fixtures;
using Bastion.Windows.Hosting;
using Microsoft.Extensions.DependencyInjection;

namespace Bastion.Tests.Health;

/// <summary>
/// Snapshots after each clean, tweak, startup or service change: changes of one kind made
/// together share a snapshot that counts them, another kind first takes the one waiting,
/// nothing is taken before the app starts listening, and the journals ask for snapshots
/// only for real changes.
/// </summary>
public sealed class HealthSnapshotSchedulerTests
{
    #region Static Fields
    private static readonly DateTimeOffset now = new DateTimeOffset(2026, 12, 20, 9, 0, 0, TimeSpan.Zero);
    private static readonly TimeSpan longWait = TimeSpan.FromHours(1);
    #endregion

    #region Fields
    private readonly MemorySnapshotStore store = new MemorySnapshotStore();
    private readonly FixedBootTimeSource boots = new FixedBootTimeSource();
    private readonly FixedMachineMemory memory = new FixedMachineMemory { TotalBytes = 16L << 30, InUseBytes = 5L << 30, SinceLastInput = TimeSpan.FromMinutes(5) };
    private readonly FixedTimeProvider clock = new FixedTimeProvider(now);
    #endregion

    #region Public Methods
    [Fact]
    public void NothingIsTakenBeforeTheAppStartsListening()
    {
        using HealthSnapshotScheduler scheduler = CreateScheduler(TimeSpan.Zero);

        scheduler.Report(new HealthCause { Trigger = HealthTrigger.Tweak, Subject = "privacy.ads" });
        scheduler.Flush();

        Assert.Empty(store.Snapshots);
    }

    [Fact]
    public void StartingTakesTheFirstSnapshotOnce()
    {
        using HealthSnapshotScheduler scheduler = CreateScheduler(longWait);
        int changes = 0;
        scheduler.SnapshotsChanged += (sender, e) => changes++;

        scheduler.Start();
        scheduler.Start();

        HealthSnapshot first = Assert.Single(store.Snapshots);
        Assert.Equal(HealthTrigger.FirstRun, first.Trigger);
        Assert.Null(first.Cause);
        Assert.Equal(1, changes);
    }

    [Fact]
    public void TheStartupTimeOfARestartIsFilledInByTheMinuteCheckOnceWindowsWritesIt()
    {
        FixedTimeProvider manual = new FixedTimeProvider(now) { ManualTimers = true };
        boots.StartedAt = now.AddDays(-1);
        HealthRecorder recorder = new HealthRecorder(store, boots, new FixedProcessCounter { Count = 180 }, memory, [], new FixedDriveSummaryProvider(), manual, "C:\\");
        recorder.Take(HealthTrigger.FirstRun);
        boots.StartedAt = now.AddSeconds(-40);
        using HealthSnapshotScheduler scheduler = new HealthSnapshotScheduler(recorder, manual, longWait);
        int changes = 0;
        scheduler.SnapshotsChanged += (sender, e) => changes++;

        scheduler.Start();
        Assert.Equal(HealthTrigger.Restart, store.Snapshots[^1].Trigger);
        Assert.Null(store.Snapshots[^1].StartupSeconds);
        Assert.Equal(1, manual.TimerCount);

        manual.Advance(TimeSpan.FromMinutes(1));
        Assert.Null(store.Snapshots[^1].StartupSeconds);
        Assert.Equal(1, manual.TimerCount);

        boots.Latest = new BootRecord { Duration = TimeSpan.FromSeconds(31), RecordedAt = now.AddMinutes(1) };
        manual.Advance(TimeSpan.FromMinutes(1));

        Assert.Equal(31, store.Snapshots[^1].StartupSeconds);
        Assert.Equal(2, changes);
        Assert.Equal(0, manual.TimerCount);
    }

    [Fact]
    public void ListeningFromTheCommandLineTakesNoFirstSnapshotButEachChangeAtOnce()
    {
        using HealthSnapshotScheduler scheduler = CreateScheduler(TimeSpan.Zero);
        Assert.True(scheduler.Listen());

        scheduler.Report(new HealthCause { Trigger = HealthTrigger.Clean, BytesFreed = 3L << 30 });

        HealthSnapshot snapshot = Assert.Single(store.Snapshots);
        Assert.Equal(HealthTrigger.Clean, snapshot.Trigger);
        Assert.Equal(3L << 30, snapshot.Cause!.BytesFreed);
    }

    [Fact]
    public void ChangesOfOneKindMadeTogetherShareOneSnapshot()
    {
        using HealthSnapshotScheduler scheduler = CreateScheduler(longWait);
        scheduler.Listen();

        scheduler.Report(new HealthCause { Trigger = HealthTrigger.Startup, Subject = "Chat", TurnedOn = false });
        scheduler.Report(new HealthCause { Trigger = HealthTrigger.Startup, Subject = "Updater", TurnedOn = false });
        Assert.Empty(store.Snapshots);
        scheduler.Flush();

        HealthSnapshot snapshot = Assert.Single(store.Snapshots);
        Assert.Equal(HealthTrigger.Startup, snapshot.Trigger);
        Assert.Equal(2, snapshot.Cause!.Count);
        Assert.Null(snapshot.Cause.Subject);
        Assert.False(snapshot.Cause.TurnedOn);
    }

    [Fact]
    public void AChangeOfAnotherKindFirstTakesTheSnapshotWaiting()
    {
        using HealthSnapshotScheduler scheduler = CreateScheduler(longWait);
        scheduler.Listen();

        scheduler.Report(new HealthCause { Trigger = HealthTrigger.Tweak, Subject = "privacy.ads", TurnedOn = true });
        scheduler.Report(new HealthCause { Trigger = HealthTrigger.Service, Subject = "Fax", StartType = ServiceStartType.Manual });

        HealthSnapshot tweak = Assert.Single(store.Snapshots);
        Assert.Equal(HealthTrigger.Tweak, tweak.Trigger);
        Assert.Equal("privacy.ads", tweak.Cause!.Subject);

        scheduler.Flush();
        Assert.Equal(2, store.Snapshots.Count);
        Assert.Equal(ServiceStartType.Manual, store.Snapshots[1].Cause!.StartType);
    }

    [Fact]
    public void MergedCleansAddUpTheSpaceFreed()
    {
        HealthCause first = new HealthCause { Trigger = HealthTrigger.Clean, BytesFreed = 2L << 30 };
        HealthCause merged = first.Merge(new HealthCause { Trigger = HealthTrigger.Clean, BytesFreed = 1L << 30 });

        Assert.Equal(2, merged.Count);
        Assert.Equal(3L << 30, merged.BytesFreed);
    }

    [Fact]
    public void ASnapshotThatCannotBeKeptDoesNotFailTheChange()
    {
        store.Fails = true;
        using HealthSnapshotScheduler scheduler = CreateScheduler(TimeSpan.Zero);
        scheduler.Listen();

        scheduler.Report(new HealthCause { Trigger = HealthTrigger.Tweak });

        Assert.Empty(store.Snapshots);
    }

    [Fact]
    public void TheJournalsAskForASnapshotOnlyAfterARealChange()
    {
        using HealthSnapshotScheduler scheduler = CreateScheduler(TimeSpan.Zero);
        scheduler.Listen();
        RecordingCleanJournal cleans = new RecordingCleanJournal();
        HealthReportingCleanJournal cleanJournal = new HealthReportingCleanJournal(cleans, scheduler);

        cleanJournal.Write(new CleanRun { Id = "plan", Mode = CleanMode.Plan });
        cleanJournal.Write(new CleanRun { Id = "nothing", Mode = CleanMode.Apply });
        Assert.Empty(store.Snapshots);
        Assert.Equal(2, cleans.Runs.Count);

        cleanJournal.Write(new CleanRun { Id = "clean", Mode = CleanMode.Apply, BytesFreed = 5L << 30, Deleted = [new CleanDeletion { Path = @"C:\Temp\a.tmp", Removed = true, BytesFreed = 5L << 30 }] });
        HealthSnapshot clean = Assert.Single(store.Snapshots);
        Assert.Equal(5L << 30, clean.Cause!.BytesFreed);
    }

    [Fact]
    public void AServiceChangeKeepsTheStartTypeOnlyWhenItSetOne()
    {
        using HealthSnapshotScheduler scheduler = CreateScheduler(TimeSpan.Zero);
        scheduler.Listen();
        HealthReportingServiceJournal journal = new HealthReportingServiceJournal(new RecordingServiceJournal(), scheduler);

        journal.Write(new ServiceChange { Id = "1", ServiceName = "Fax", DisplayName = "Fax", Kind = ServiceChangeKind.StartType, WasStartType = ServiceStartType.Automatic, StartType = ServiceStartType.Manual });
        journal.Write(new ServiceChange { Id = "2", ServiceName = "Fax", DisplayName = "Fax", Kind = ServiceChangeKind.Start, WasStartType = ServiceStartType.Manual, StartType = ServiceStartType.Manual });

        Assert.Equal(ServiceStartType.Manual, store.Snapshots[0].Cause!.StartType);
        Assert.Null(store.Snapshots[1].Cause!.StartType);
        Assert.Equal("Fax", store.Snapshots[1].Cause!.Subject);
    }

    [Fact]
    public void TheServicesWrapEveryJournalSoEachChangeAsksForASnapshot()
    {
        using TemporaryFolder folder = new TemporaryFolder();
        ServiceCollection services = new ServiceCollection();
        services.AddSingleton<IAppDataFolder>(new FixedAppDataFolder(folder.Root));
        services.AddBastionCleaning(AppContext.BaseDirectory);
        services.AddBastionStartup();
        services.AddBastionServices();
        services.AddBastionTweaks();
        services.AddBastionHealthSnapshots(TimeSpan.Zero);
        using ServiceProvider provider = services.BuildServiceProvider();

        Assert.IsType<HealthReportingCleanJournal>(provider.GetRequiredService<ICleanJournal>());
        Assert.IsType<HealthReportingTweakJournal>(provider.GetRequiredService<ITweakJournal>());
        Assert.IsType<HealthReportingStartupJournal>(provider.GetRequiredService<IStartupJournal>());
        Assert.IsType<HealthReportingServiceJournal>(provider.GetRequiredService<IServiceJournal>());
        Assert.Same(provider.GetRequiredService<ITweakJournal>(), provider.GetRequiredService<ITweakJournal>());
    }
    #endregion

    #region Private Methods
    private HealthSnapshotScheduler CreateScheduler(TimeSpan delay)
    {
        HealthRecorder recorder = new HealthRecorder(store, boots, new FixedProcessCounter { Count = 180 }, memory, [], new FixedDriveSummaryProvider(), clock, "C:\\");
        return new HealthSnapshotScheduler(recorder, clock, delay);
    }
    #endregion

    #region Nested Types
    private sealed class RecordingCleanJournal : ICleanJournal
    {
        public List<CleanRun> Runs { get; } = [];

        public void Write(CleanRun run)
        {
            Runs.Add(run);
        }

        public IReadOnlyList<CleanRun> ReadAll()
        {
            return Runs;
        }
    }

    private sealed class RecordingServiceJournal : IServiceJournal
    {
        private readonly List<ServiceChange> changes = [];

        public void Write(ServiceChange change)
        {
            changes.Add(change);
        }

        public IReadOnlyList<ServiceChange> ReadAll()
        {
            return changes;
        }
    }
    #endregion
}
