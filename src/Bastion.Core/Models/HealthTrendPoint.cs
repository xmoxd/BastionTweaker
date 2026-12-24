namespace Bastion.Core.Models;

/// <summary>
/// One value of a measure at the time of a snapshot.
/// </summary>
public sealed class HealthTrendPoint
{
    #region Properties
    public required DateTimeOffset TakenAt { get; init; }

    public required double Value { get; init; }
    #endregion
}
