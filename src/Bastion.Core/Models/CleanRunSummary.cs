using Bastion.Core.Enums;

namespace Bastion.Core.Models;

/// <summary>
/// One line of "journal list": a clean run without its item lists.
/// </summary>
public sealed class CleanRunSummary
{
    #region Properties
    public required string Id { get; init; }

    public CleanMode Mode { get; init; }

    public CleanOutcome Outcome { get; init; }

    public DateTimeOffset StartedAt { get; init; }

    public DateTimeOffset FinishedAt { get; init; }

    public string? PlanId { get; init; }

    /// <summary>
    /// Items in the plan.
    /// </summary>
    public int ItemCount { get; init; }

    /// <summary>
    /// Size on disk the plan listed, in bytes.
    /// </summary>
    public long PlannedSizeOnDisk { get; init; }

    public long DeletedFileCount { get; init; }

    public int SkippedCount { get; init; }

    public long BytesFreed { get; init; }

    public string? Message { get; init; }
    #endregion

    #region Static Methods
    public static CleanRunSummary From(CleanRun run)
    {
        return new CleanRunSummary
        {
            Id = run.Id,
            Mode = run.Mode,
            Outcome = run.Outcome,
            StartedAt = run.StartedAt,
            FinishedAt = run.FinishedAt,
            PlanId = run.PlanId,
            ItemCount = run.Plan?.Items.Count ?? 0,
            PlannedSizeOnDisk = run.Plan?.TotalSizeOnDisk ?? 0,
            DeletedFileCount = run.Deleted.Sum(deletion => deletion.FileCount),
            SkippedCount = run.Skipped.Count,
            BytesFreed = run.BytesFreed,
            Message = run.Message
        };
    }
    #endregion
}
