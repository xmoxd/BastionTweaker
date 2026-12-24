using Bastion.Core.Enums;

namespace Bastion.Core.Models;

/// <summary>
/// One clean run: the plan it made or applied, what it deleted, what it skipped and why,
/// and the space it freed.
/// </summary>
public sealed class CleanRun
{
    #region Properties
    /// <summary>
    /// Identifier of the run: 32 hexadecimal characters.
    /// </summary>
    public required string Id { get; init; }

    public CleanMode Mode { get; init; }

    public CleanOutcome Outcome { get; init; }

    public DateTimeOffset StartedAt { get; init; }

    public DateTimeOffset FinishedAt { get; init; }

    /// <summary>
    /// Identifier of the plan, or null when no plan was found.
    /// </summary>
    public string? PlanId { get; init; }

    public CleanPlan? Plan { get; init; }

    public IReadOnlyList<CleanDeletion> Deleted { get; init; } = [];

    public IReadOnlyList<CleanSkip> Skipped { get; init; } = [];

    public long BytesFreed { get; init; }

    /// <summary>
    /// Why the run was refused, or null.
    /// </summary>
    public string? Message { get; init; }
    #endregion
}
