namespace Bastion.Core.Models;

/// <summary>
/// The result of one removal: each app's outcome, or why the restore point that was asked
/// for first could not be made, in which case nothing was removed.
/// </summary>
public sealed record BuiltInRemovalReport
{
    #region Properties
    public IReadOnlyList<BuiltInRemovalOutcome> Outcomes { get; init; } = [];

    public bool RestorePointFailed { get; init; }

    public string? RestorePointDetail { get; init; }
    #endregion
}
