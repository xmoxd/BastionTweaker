using Bastion.Core.Enums;

namespace Bastion.Core.Models;

/// <summary>
/// A measure's value in the first snapshot next to its value today.
/// </summary>
public sealed class HealthComparison
{
    #region Properties
    public required HealthMeasure Measure { get; init; }

    public required double First { get; init; }

    public required double Latest { get; init; }

    public required DateTimeOffset FirstTakenAt { get; init; }

    /// <summary>
    /// True when the change is an improvement: less for every measure but free space.
    /// </summary>
    public bool IsBetter
    {
        get
        {
            if (Measure == HealthMeasure.FreeSpace)
                return Latest > First;
            return Latest < First;
        }
    }
    #endregion
}
