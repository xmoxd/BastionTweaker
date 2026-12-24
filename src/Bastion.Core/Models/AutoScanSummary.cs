using Bastion.Core.Enums;

namespace Bastion.Core.Models;

/// <summary>
/// What an automatic scan found and did, kept so the notification can show it.
/// </summary>
public sealed record AutoScanSummary
{
    #region Properties
    public AutoScanTrigger Trigger { get; init; }

    public DateTimeOffset FinishedAt { get; init; }

    /// <summary>
    /// Bytes a clean could free without asking: the safe plan's size on disk.
    /// </summary>
    public long SafeBytes { get; init; }

    /// <summary>
    /// Bytes in findings that need the user's review.
    /// </summary>
    public long ReviewBytes { get; init; }

    /// <summary>
    /// True when "Clean safe items automatically" was on and the clean ran.
    /// </summary>
    public bool Cleaned { get; init; }

    public long CleanedBytes { get; init; }

    /// <summary>
    /// Tweaks Windows put back since they were applied.
    /// </summary>
    public int ResetTweakCount { get; init; }

    /// <summary>
    /// Files deleted at this sign-in from Unlock's "Delete at next restart" queue.
    /// </summary>
    public int DeletedAtSignIn { get; init; }
    #endregion
}
