using Bastion.Core.Enums;

namespace Bastion.Core.Models;

/// <summary>
/// Git's answer for one folder.
/// </summary>
public sealed class GitTrackingResult
{
    #region Properties
    public required GitTracking State { get; init; }

    /// <summary>
    /// For <see cref="GitTracking.Tracked"/>, the full path of one tracked file: the first
    /// one git listed inside the folder.
    /// </summary>
    public string? TrackedFile { get; init; }

    /// <summary>
    /// For <see cref="GitTracking.Failed"/> and <see cref="GitTracking.TimedOut"/>, why git
    /// could not answer.
    /// </summary>
    public string? Detail { get; init; }
    #endregion
}
