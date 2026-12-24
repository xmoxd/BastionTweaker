namespace Bastion.Core.Models;

/// <summary>
/// Exactly what a clean run would delete, made by "clean storage --plan". Making a plan
/// deletes nothing. A plan can be applied only while it is fresh.
/// </summary>
public sealed class CleanPlan
{
    #region Properties
    /// <summary>
    /// Identifier of the plan: 32 hexadecimal characters.
    /// </summary>
    public required string Id { get; init; }

    public DateTimeOffset CreatedAt { get; init; }

    /// <summary>
    /// The build roots the plan searched, so applying it checks against the same roots.
    /// </summary>
    public IReadOnlyList<string> BuildRoots { get; init; } = [];

    /// <summary>
    /// The paths the plan left out. Applying the plan keeps them out too.
    /// </summary>
    public IReadOnlyList<string> Exclusions { get; init; } = [];

    public IReadOnlyList<CleanPlanItem> Items { get; init; } = [];

    public long TotalSizeOnDisk { get; init; }

    public long TotalFileCount { get; init; }
    #endregion
}
