namespace Bastion.Core.Models;

/// <summary>
/// The complete result of one storage scan: totals per category, every finding and
/// everything that could not be checked.
/// </summary>
public sealed class StorageScanReport
{
    #region Properties
    /// <summary>
    /// When the scan started.
    /// </summary>
    public DateTimeOffset StartedAt { get; init; }

    /// <summary>
    /// How long the scan took.
    /// </summary>
    public TimeSpan Elapsed { get; init; }

    /// <summary>
    /// True when the scan ran with administrator rights. Without them some detectors
    /// report issues instead of findings.
    /// </summary>
    public bool IsElevated { get; init; }

    /// <summary>
    /// Totals for every category that was scanned, in category order.
    /// </summary>
    public IReadOnlyList<StorageCategoryTotal> Totals { get; init; } = [];

    /// <summary>
    /// All findings, ordered by category and then by size on disk, largest first.
    /// </summary>
    public IReadOnlyList<StorageFinding> Findings { get; init; } = [];

    /// <summary>
    /// Everything the detectors could not check.
    /// </summary>
    public IReadOnlyList<StorageScanIssue> Issues { get; init; } = [];
    #endregion
}
