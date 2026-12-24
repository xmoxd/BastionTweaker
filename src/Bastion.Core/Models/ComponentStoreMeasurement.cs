namespace Bastion.Core.Models;

/// <summary>
/// The last measurement of the component store: what DISM said component cleanup could
/// reclaim, as a finding, and when it was measured. It is kept until it is replaced.
/// </summary>
public sealed class ComponentStoreMeasurement
{
    #region Properties
    public required StorageFinding Finding { get; init; }

    public required DateTimeOffset MeasuredAt { get; init; }
    #endregion
}
