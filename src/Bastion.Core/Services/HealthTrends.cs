using Bastion.Core.Enums;
using Bastion.Core.Models;

namespace Bastion.Core.Services;

/// <summary>
/// Turns stored snapshots into the series and the before-and-after comparison the Health
/// page shows. A snapshot without a value for a measure is skipped for that measure; a
/// start-up time is counted once per Windows start, however many snapshots carry it.
/// </summary>
public static class HealthTrends
{
    #region Constants
    /// <summary>
    /// How many points a trend line shows at most.
    /// </summary>
    public const int MaximumPoints = 30;
    #endregion

    #region Public Methods
    public static double? ValueOf(HealthSnapshot snapshot, HealthMeasure measure)
    {
        switch (measure)
        {
            case HealthMeasure.StartupTime:
                return snapshot.StartupSeconds;
            case HealthMeasure.RunningProcesses:
                return snapshot.ProcessCount;
            case HealthMeasure.IdleMemory:
                return snapshot.IdleMemoryBytes;
            case HealthMeasure.StartupApps:
                return snapshot.StartupAppsOn;
            case HealthMeasure.FreeSpace:
                return snapshot.FreeSpaceBytes;
            default:
                return null;
        }
    }

    public static IReadOnlyList<HealthTrendPoint> Series(IReadOnlyList<HealthSnapshot> snapshots, HealthMeasure measure)
    {
        List<HealthTrendPoint> points = AllPoints(snapshots, measure);
        if (points.Count > MaximumPoints)
            return points.Skip(points.Count - MaximumPoints).ToList();
        return points;
    }

    public static HealthTrendPoint? Latest(IReadOnlyList<HealthSnapshot> snapshots, HealthMeasure measure)
    {
        IReadOnlyList<HealthTrendPoint> series = Series(snapshots, measure);
        if (series.Count == 0)
            return null;
        return series[series.Count - 1];
    }

    /// <summary>
    /// The first value Bastion recorded for each measure next to the latest, for each measure
    /// that has at least two values.
    /// </summary>
    public static IReadOnlyList<HealthComparison> BeforeAndAfter(IReadOnlyList<HealthSnapshot> snapshots)
    {
        List<HealthComparison> comparisons = [];
        foreach (HealthMeasure measure in Enum.GetValues<HealthMeasure>())
        {
            List<HealthTrendPoint> all = AllPoints(snapshots, measure);
            if (all.Count < 2)
                continue;
            comparisons.Add(new HealthComparison { Measure = measure, First = all[0].Value, Latest = all[all.Count - 1].Value, FirstTakenAt = all[0].TakenAt });
        }

        return comparisons;
    }
    #endregion

    #region Private Methods
    private static List<HealthTrendPoint> AllPoints(IReadOnlyList<HealthSnapshot> snapshots, HealthMeasure measure)
    {
        List<HealthTrendPoint> points = [];
        HashSet<DateTimeOffset> boots = [];
        foreach (HealthSnapshot snapshot in snapshots.OrderBy(s => s.TakenAt))
        {
            double? value = ValueOf(snapshot, measure);
            if (value == null)
                continue;
            if (measure == HealthMeasure.StartupTime && snapshot.BootRecordedAt != null && !boots.Add(snapshot.BootRecordedAt.Value))
                continue;
            points.Add(new HealthTrendPoint { TakenAt = snapshot.TakenAt, Value = value.Value });
        }

        return points;
    }
    #endregion
}
