using Bastion.Core.Enums;

namespace Bastion.Core.Models;

/// <summary>
/// A file, folder or link a clean run left in place, and why.
/// </summary>
public sealed class CleanSkip
{
    #region Properties
    public required string Path { get; init; }

    public required CleanSkipReason Reason { get; init; }

    /// <summary>
    /// More about the reason, such as the Windows error or where the path resolved.
    /// </summary>
    public string? Detail { get; init; }
    #endregion
}
