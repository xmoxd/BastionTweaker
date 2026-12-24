using Bastion.Core.Enums;

namespace Bastion.Core.Models;

/// <summary>
/// Something a storage scan could not check, attributed to the category whose
/// detector ran into it.
/// </summary>
public sealed class StorageScanIssue
{
    #region Properties
    /// <summary>
    /// The category whose detector reported the issue.
    /// </summary>
    public required StorageCategory Category { get; init; }

    /// <summary>
    /// One English sentence describing what could not be checked and why.
    /// </summary>
    public required string Message { get; init; }
    #endregion
}
