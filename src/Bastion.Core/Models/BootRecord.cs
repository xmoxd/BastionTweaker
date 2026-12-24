namespace Bastion.Core.Models;

/// <summary>
/// How long one Windows start took, from Windows' own diagnostics record.
/// </summary>
public sealed class BootRecord
{
    #region Properties
    public required TimeSpan Duration { get; init; }

    /// <summary>
    /// When Windows recorded it, which tells one start from the next.
    /// </summary>
    public required DateTimeOffset RecordedAt { get; init; }
    #endregion
}
