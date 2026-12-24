using Bastion.Core.Enums;
using Bastion.Core.Models;
using Bastion.Core.Services;

namespace Bastion.Tests.Health;

public sealed class HealthTrendsTests
{
    #region Static Fields
    private static readonly DateTimeOffset start = new DateTimeOffset(2026, 11, 1, 9, 0, 0, TimeSpan.Zero);
    #endregion

    #region Public Methods
    [Fact]
    public void AStartUpTimeCountsOncePerWindowsStart()
    {
        List<HealthSnapshot> snapshots = [Snapshot(0, 60, start, 200), Snapshot(1, 60, start, 190), Snapshot(2, 40, start.AddDays(2), 150)];

        IReadOnlyList<HealthTrendPoint> startup = HealthTrends.Series(snapshots, HealthMeasure.StartupTime);
        IReadOnlyList<HealthTrendPoint> processes = HealthTrends.Series(snapshots, HealthMeasure.RunningProcesses);

        Assert.Equal([60.0, 40.0], startup.Select(p => p.Value));
        Assert.Equal([200.0, 190.0, 150.0], processes.Select(p => p.Value));
    }

    [Fact]
    public void BeforeAndAfterComparesTheFirstValueWithTheLatest()
    {
        List<HealthSnapshot> snapshots = [Snapshot(2, 40, start.AddDays(2), 150, freeSpace: 200), Snapshot(0, 60, start, 200, freeSpace: 100)];

        IReadOnlyList<HealthComparison> comparisons = HealthTrends.BeforeAndAfter(snapshots);

        HealthComparison processes = comparisons.Single(c => c.Measure == HealthMeasure.RunningProcesses);
        Assert.Equal(200, processes.First);
        Assert.Equal(150, processes.Latest);
        Assert.True(processes.IsBetter);
        HealthComparison space = comparisons.Single(c => c.Measure == HealthMeasure.FreeSpace);
        Assert.True(space.IsBetter);
        Assert.DoesNotContain(comparisons, c => c.Measure == HealthMeasure.IdleMemory);
    }

    [Fact]
    public void ATrendShowsTheLatestPointsOnly()
    {
        List<HealthSnapshot> snapshots = Enumerable.Range(0, 40).Select(i => Snapshot(i, null, null, 100 + i)).ToList();

        IReadOnlyList<HealthTrendPoint> series = HealthTrends.Series(snapshots, HealthMeasure.RunningProcesses);

        Assert.Equal(HealthTrends.MaximumPoints, series.Count);
        Assert.Equal(139, series[series.Count - 1].Value);
        Assert.Equal(139, HealthTrends.Latest(snapshots, HealthMeasure.RunningProcesses)?.Value);
        Assert.Null(HealthTrends.Latest(snapshots, HealthMeasure.StartupTime));
    }
    #endregion

    #region Static Methods
    private static HealthSnapshot Snapshot(int day, double? startupSeconds, DateTimeOffset? boot, int processes, long? freeSpace = null)
    {
        return new HealthSnapshot { Id = "s" + day, TakenAt = start.AddDays(day).AddHours(1), Trigger = HealthTrigger.Clean, StartupSeconds = startupSeconds, BootRecordedAt = boot, ProcessCount = processes, FreeSpaceBytes = freeSpace };
    }
    #endregion
}
