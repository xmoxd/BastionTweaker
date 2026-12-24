using Bastion.Core.Enums;

namespace Bastion.Presentation.Models;

/// <summary>
/// One measure on the Health page: its latest value, how it changed since the first
/// snapshot (or why there is no value yet), the trend line's points and where the value
/// comes from.
/// </summary>
public sealed record HealthTile(HealthMeasure Measure, string Glyph, string Title, string ValueText, string NoteText, bool IsBetter, IReadOnlyList<double> Trend, string Footer)
{
    #region Properties
    /// <summary>
    /// The note reads in the ordinary colour: no change, a change for the worse, or a value
    /// still missing.
    /// </summary>
    public bool IsNeutral
    {
        get
        {
            return !IsBetter;
        }
    }

    public bool HasTrend
    {
        get
        {
            return Trend.Count >= 2;
        }
    }

    public bool HasNoTrend
    {
        get
        {
            return Trend.Count < 2;
        }
    }
    #endregion
}
