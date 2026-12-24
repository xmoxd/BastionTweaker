using Bastion.Core.Enums;

namespace Bastion.Core.Models;

/// <summary>
/// The findings of one category added up, overall and split by safety level.
/// </summary>
public sealed class StorageCategoryTotal
{
    #region Properties
    /// <summary>
    /// The category the totals belong to.
    /// </summary>
    public required StorageCategory Category { get; init; }

    /// <summary>
    /// Number of findings in the category.
    /// </summary>
    public int FindingCount { get; init; }

    /// <summary>
    /// Sum of the sizes on disk of all findings, in bytes.
    /// </summary>
    public long SizeOnDisk { get; init; }

    /// <summary>
    /// Sum of the logical sizes of all findings, in bytes.
    /// </summary>
    public long LogicalSize { get; init; }

    /// <summary>
    /// Size on disk of the findings marked safe, in bytes.
    /// </summary>
    public long SafeSizeOnDisk { get; init; }

    /// <summary>
    /// Size on disk of the findings that need review, in bytes.
    /// </summary>
    public long ReviewSizeOnDisk { get; init; }

    /// <summary>
    /// Size on disk of the protected findings, in bytes.
    /// </summary>
    public long ProtectedSizeOnDisk { get; init; }
    #endregion
}
