using System.Globalization;
using Bastion.Core.Enums;
using Bastion.Core.Models;
using Bastion.Core.Services;
using Bastion.Presentation.Models;
using Bastion.Presentation.ViewModels;
using Bastion.Tests.Doubles;
using Bastion.Tests.Fixtures;
using Bastion.Tests.Health;

namespace Bastion.Tests.Presentation;

/// <summary>
/// The Health page in the person's words: the latest value of each measure with its change
/// since the first snapshot and its trend, the first snapshot alone, values not recorded
/// yet, the before-and-after table and the change each snapshot followed.
/// </summary>
public sealed class HealthViewModelTests : IDisposable
{
    #region Constants
    private const long Gigabyte = 1L << 30;
    #endregion

    #region Static Fields
    private static readonly TimeSpan localOffset = TimeZoneInfo.Local.GetUtcOffset(new DateTime(2026, 12, 21, 15, 0, 0));
    private static readonly DateTimeOffset now = new DateTimeOffset(2026, 12, 21, 15, 0, 0, localOffset);
    #endregion

    #region Fields
    private readonly CultureInfo originalCulture = CultureInfo.CurrentCulture;
    private readonly FixedTimeProvider clock = new FixedTimeProvider(now);
    private readonly MemorySnapshotStore store = new MemorySnapshotStore();
    private readonly TweakMachine tweaks = new TweakMachine();
    #endregion

    public HealthViewModelTests()
    {
        CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo("en-US");
    }

    #region Public Methods
    [Fact]
    public async Task EachMeasureShowsItsLatestValueTheChangeSinceTheFirstAndATrend()
    {
        SeedFigmaSnapshots();

        HealthViewModel health = await LoadAsync();

        Assert.Equal("Bastion takes a snapshot at its first start and after each clean, tweak, startup or service change. The last one was today at 2:02 PM, after a clean.", health.IntroText);
        AssertTile(health.StartupTile, "Start-up time", "24 s", "17 s faster than the first snapshot", true, "From Windows' own diagnostics record");
        AssertTile(health.ProcessesTile, "Running processes", "186", "45 fewer than the first snapshot", true, "Counted when the PC is quiet");
        AssertTile(health.MemoryTile, "Memory in use when idle", "5.8 GB of 32 GB", "1.6 GB less than the first snapshot", true, "Measured after a quiet minute");
        AssertTile(health.AppsTile, "Startup apps turned on", "9", "8 fewer than the first snapshot", true, "From the Startup page");
        AssertTile(health.SpaceTile, "Free space on Windows (C:)", "214 GB", "66 GB more than the first snapshot", true, "Of 953 GB");
        Assert.Equal([41, 36, 33, 29, 24], health.StartupTile!.Trend);
        Assert.True(health.StartupTile.HasTrend);
    }

    [Fact]
    public async Task TheBeforeAndAfterTableComparesTheFirstSnapshotWithToday()
    {
        SeedFigmaSnapshots();

        HealthViewModel health = await LoadAsync();

        Assert.True(health.HasComparison);
        Assert.Equal("The first snapshot, on 12 November 2026, compared with today.", health.ComparisonIntro);
        Assert.Equal("12 Nov 2026", health.FirstHeader);
        Assert.Equal("Today", health.LatestHeader);
        Assert.Equal(5, health.Comparisons.Count);
        Assert.Equal(new HealthComparisonRow("Start-up time", "41 s", "24 s", "17 s faster", true), health.Comparisons[0]);
        Assert.Equal(new HealthComparisonRow("Memory in use when idle", "7.4 GB", "5.8 GB", "1.6 GB less", true), health.Comparisons[2]);
        Assert.Equal(new HealthComparisonRow("Free space on Windows (C:)", "148 GB", "214 GB", "66 GB more", true), health.Comparisons[4]);
    }

    [Fact]
    public async Task EachSnapshotSaysWhichChangeItFollowedNewestFirst()
    {
        SeedFigmaSnapshots();

        HealthViewModel health = await LoadAsync();

        Assert.Equal(
            [
                new HealthSnapshotRow("Today, 2:02 PM", "After a clean: 46.8 GB freed"),
                new HealthSnapshotRow("18 December, 9:40 AM", "After a tweak: Turn off web results in Start search"),
                new HealthSnapshotRow("15 December, 8:12 PM", "After turning off 2 startup apps"),
                new HealthSnapshotRow("9 December, 6:31 PM", "After a service change: Fax set to start when needed"),
                new HealthSnapshotRow("12 November, 10:15 AM", "First start of Bastion")
            ],
            health.Snapshots);
    }

    [Theory]
    [InlineData(HealthTrigger.Tweak, 1, "annoyances.web-results-in-search", false, null, null, "After undoing a tweak: Turn off web results in Start search")]
    [InlineData(HealthTrigger.Tweak, 3, null, null, null, null, "After 3 tweak changes")]
    [InlineData(HealthTrigger.Tweak, 1, "no.such.tweak", true, null, null, "After a tweak")]
    [InlineData(HealthTrigger.Startup, 1, "Contoso Chat", false, null, null, "After turning off a startup app: Contoso Chat")]
    [InlineData(HealthTrigger.Startup, 2, null, true, null, null, "After turning on 2 startup apps")]
    [InlineData(HealthTrigger.Startup, 3, null, null, null, null, "After 3 startup changes")]
    [InlineData(HealthTrigger.Service, 1, "Fax", null, ServiceStartType.Disabled, null, "After a service change: Fax turned off")]
    [InlineData(HealthTrigger.Service, 1, "Fax", null, ServiceStartType.Automatic, null, "After a service change: Fax set to start automatically")]
    [InlineData(HealthTrigger.Service, 1, "Fax", null, null, null, "After a service change: Fax")]
    [InlineData(HealthTrigger.Service, 2, null, null, null, null, "After 2 service changes")]
    [InlineData(HealthTrigger.Clean, 2, null, null, null, 3221225472L, "After 2 cleans: 3.0 GB freed")]
    public async Task TheChangeASnapshotFollowedIsDescribed(HealthTrigger trigger, int count, string? subject, bool? turnedOn, ServiceStartType? startType, long? bytesFreed, string expected)
    {
        store.Save(Snapshot(trigger, new HealthCause { Trigger = trigger, Count = count, Subject = subject, TurnedOn = turnedOn, StartType = startType, BytesFreed = bytesFreed }, now.AddHours(-1), 24, 186, 5.8, 9, 214));

        HealthViewModel health = await LoadAsync();

        Assert.Equal(expected, health.Snapshots[0].DetailText);
    }

    [Fact]
    public async Task TheFirstSnapshotAloneHasNoTrendOrComparisonYet()
    {
        store.Save(Snapshot(HealthTrigger.FirstRun, null, now.Date.AddHours(10).AddMinutes(15), null, 231, 7.4, 17, 148));

        HealthViewModel health = await LoadAsync();

        Assert.Equal("Bastion took its first snapshot of this PC today at 10:15 AM. It takes another after each clean, tweak, startup or service change, and shows how things change.", health.IntroText);
        AssertTile(health.StartupTile, "Start-up time", "Not recorded yet", "Windows records it at the next restart", false, "From Windows' own diagnostics record");
        AssertTile(health.ProcessesTile, "Running processes", "231", "First snapshot, today at 10:15 AM", false, "Counted when the PC is quiet");
        Assert.True(health.ProcessesTile!.HasNoTrend);
        Assert.False(health.HasComparison);
        Assert.True(health.HasNoComparison);
        Assert.Equal([new HealthSnapshotRow("Today, 10:15 AM", "First start of Bastion")], health.Snapshots);
    }

    [Fact]
    public async Task AChangeForTheWorseOrNoneIsNotShownAsBetter()
    {
        store.Save(Snapshot(HealthTrigger.FirstRun, null, now.AddDays(-10), 30, 180, null, 9, 200));
        store.Save(Snapshot(HealthTrigger.Restart, null, now.AddDays(-1), 34, 180, null, 11, 190));

        HealthViewModel health = await LoadAsync();

        Assert.Equal("The last one was yesterday at 3:00 PM, after Windows started again.", health.IntroText.Substring(health.IntroText.IndexOf("The last", StringComparison.Ordinal)));
        AssertTile(health.StartupTile, "Start-up time", "34 s", "4 s slower than the first snapshot", false, "From Windows' own diagnostics record");
        AssertTile(health.ProcessesTile, "Running processes", "180", "Same as the first snapshot", false, "Counted when the PC is quiet");
        AssertTile(health.MemoryTile, "Memory in use when idle", "Not measured yet", "Bastion measures it after a quiet minute", false, "Measured after a quiet minute");
        AssertTile(health.AppsTile, "Startup apps turned on", "11", "2 more than the first snapshot", false, "From the Startup page");
        AssertTile(health.SpaceTile, "Free space on Windows (C:)", "190 GB", "10 GB less than the first snapshot", false, "Of 953 GB");
        Assert.Equal("The first snapshot, on 11 December 2026, compared with the latest, on 20 December 2026.", health.ComparisonIntro);
        Assert.Equal("20 Dec 2026", health.LatestHeader);
        Assert.Equal("No change", health.Comparisons.Single(c => c.Title == "Running processes").ChangeText);
    }

    [Fact]
    public async Task ANewSnapshotIsShownWithoutOpeningThePageAgain()
    {
        SeedFigmaSnapshots();
        HealthRecorder recorder = CreateRecorder();
        using HealthSnapshotScheduler scheduler = new HealthSnapshotScheduler(recorder, clock, TimeSpan.Zero);
        HealthViewModel health = new HealthViewModel(recorder, scheduler, tweaks.Manager, new ResourceFileStrings(), clock);
        await health.LoadAsync(CancellationToken.None);
        scheduler.Listen();

        scheduler.Report(new HealthCause { Trigger = HealthTrigger.Service, Subject = "Fax", StartType = ServiceStartType.Disabled });
        await WaitForAsync(() => health.Snapshots.Count == 6);

        Assert.Equal("After a service change: Fax turned off", health.Snapshots[0].DetailText);
    }

    [Fact]
    public async Task SnapshotsThatCannotBeReadShowAWarning()
    {
        HealthRecorder recorder = new HealthRecorder(new UnreadableStore(), new FixedBootTimeSource(), new FixedProcessCounter(), new FixedMachineMemory(), [], new FixedDriveSummaryProvider(), clock, "C:\\");
        using HealthSnapshotScheduler scheduler = new HealthSnapshotScheduler(recorder, clock, TimeSpan.Zero);
        HealthViewModel health = new HealthViewModel(recorder, scheduler, tweaks.Manager, new ResourceFileStrings(), clock);

        await health.LoadAsync(CancellationToken.None);

        Assert.True(health.LoadFailed);
        Assert.False(health.IsShown);
    }

    public void Dispose()
    {
        CultureInfo.CurrentCulture = originalCulture;
        tweaks.Dispose();
    }
    #endregion

    #region Private Methods
    /// <summary>
    /// The five snapshots of the Figma frame: the first start on 12 November and changes up
    /// to a clean today at 14:02.
    /// </summary>
    private void SeedFigmaSnapshots()
    {
        DateTimeOffset today = new DateTimeOffset(now.Date, localOffset);
        store.Save(Snapshot(HealthTrigger.FirstRun, null, today.AddDays(-39).AddHours(10).AddMinutes(15), 41, 231, 7.4, 17, 148));
        store.Save(Snapshot(HealthTrigger.Service, new HealthCause { Trigger = HealthTrigger.Service, Subject = "Fax", StartType = ServiceStartType.Manual }, today.AddDays(-12).AddHours(18).AddMinutes(31), 36, 219, 7.1, 16, 152));
        store.Save(Snapshot(HealthTrigger.Startup, new HealthCause { Trigger = HealthTrigger.Startup, Count = 2, TurnedOn = false }, today.AddDays(-6).AddHours(20).AddMinutes(12), 33, 205, 6.6, 14, 161));
        store.Save(Snapshot(HealthTrigger.Tweak, new HealthCause { Trigger = HealthTrigger.Tweak, Subject = "annoyances.web-results-in-search", TurnedOn = true }, today.AddDays(-3).AddHours(9).AddMinutes(40), 29, 197, 6.2, 12, 167));
        store.Save(Snapshot(HealthTrigger.Clean, new HealthCause { Trigger = HealthTrigger.Clean, BytesFreed = (long)(46.8 * Gigabyte) }, today.AddHours(14).AddMinutes(2), 24, 186, 5.8, 9, 214));
    }

    private async Task<HealthViewModel> LoadAsync()
    {
        HealthRecorder recorder = CreateRecorder();
        HealthSnapshotScheduler scheduler = new HealthSnapshotScheduler(recorder, clock, TimeSpan.Zero);
        HealthViewModel health = new HealthViewModel(recorder, scheduler, tweaks.Manager, new ResourceFileStrings(), clock);
        await health.LoadAsync(CancellationToken.None);
        Assert.True(health.IsShown);
        return health;
    }

    private HealthRecorder CreateRecorder()
    {
        return new HealthRecorder(store, new FixedBootTimeSource(), new FixedProcessCounter { Count = 186 }, new FixedMachineMemory { TotalBytes = 32 * Gigabyte, InUseBytes = 6 * Gigabyte, SinceLastInput = TimeSpan.FromMinutes(5) }, [], new FixedDriveSummaryProvider(), clock, "C:\\");
    }
    #endregion

    #region Static Methods
    private static void AssertTile(HealthTile? tile, string title, string value, string note, bool isBetter, string footer)
    {
        Assert.NotNull(tile);
        Assert.Equal(title, tile.Title);
        Assert.Equal(value, tile.ValueText);
        Assert.Equal(note, tile.NoteText);
        Assert.Equal(isBetter, tile.IsBetter);
        Assert.Equal(footer, tile.Footer);
    }

    private static HealthSnapshot Snapshot(HealthTrigger trigger, HealthCause? cause, DateTimeOffset takenAt, double? startupSeconds, int processes, double? idleGigabytes, int startupApps, int freeGigabytes)
    {
        return new HealthSnapshot
        {
            Id = Guid.NewGuid().ToString("N"),
            TakenAt = takenAt,
            Trigger = trigger,
            Cause = cause,
            StartupSeconds = startupSeconds,
            BootRecordedAt = startupSeconds == null ? null : takenAt.AddHours(-1),
            ProcessCount = processes,
            IdleMemoryBytes = idleGigabytes == null ? null : (long)(idleGigabytes.Value * Gigabyte),
            TotalMemoryBytes = 32 * Gigabyte,
            StartupAppsOn = startupApps,
            SystemDrive = @"C:\",
            FreeSpaceBytes = freeGigabytes * Gigabyte,
            TotalSpaceBytes = 953 * Gigabyte
        };
    }

    private static async Task WaitForAsync(Func<bool> condition)
    {
        DateTime deadline = DateTime.UtcNow.AddSeconds(10);
        while (!condition() && DateTime.UtcNow < deadline)
            await Task.Delay(20);
        Assert.True(condition());
    }
    #endregion

    #region Nested Types
    private sealed class UnreadableStore : Bastion.Core.Interfaces.IHealthSnapshotStore
    {
        public IReadOnlyList<HealthSnapshot> ReadAll()
        {
            throw new UnauthorizedAccessException("Access is denied.");
        }

        public void Save(HealthSnapshot snapshot)
        {
            throw new UnauthorizedAccessException("Access is denied.");
        }
    }
    #endregion
}
