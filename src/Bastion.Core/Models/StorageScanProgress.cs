using Bastion.Core.Enums;

namespace Bastion.Core.Models;

/// <summary>
/// Reported during a storage scan each time a detector finishes, and each time a
/// detector says how far it has come through its own work.
/// </summary>
public sealed class StorageScanProgress
{
    #region Properties
    /// <summary>
    /// The category whose detector just finished or, with <see cref="Step"/>, moved on.
    /// </summary>
    public required StorageCategory Category { get; init; }

    /// <summary>
    /// Null when the category's detector has finished; otherwise how far it has come.
    /// </summary>
    public StorageStepProgress? Step { get; init; }

    /// <summary>
    /// The categories whose detectors are still running, in scan order.
    /// </summary>
    public IReadOnlyList<StorageCategory> RunningCategories { get; init; } = [];

    /// <summary>
    /// Number of detectors finished so far.
    /// </summary>
    public int CompletedCount { get; init; }

    /// <summary>
    /// Number of detectors in the scan.
    /// </summary>
    public int TotalCount { get; init; }

    /// <summary>
    /// Space the finished detector found that is safe to clean, after exclusions and
    /// protection; zero for a step.
    /// </summary>
    public long SafeSizeOnDisk { get; init; }

    /// <summary>
    /// Space this detector found that needs review.
    /// </summary>
    public long ReviewSizeOnDisk { get; init; }
    #endregion
}
