namespace Bastion.Core.Enums;

/// <summary>
/// How a move to another drive ended.
/// </summary>
public enum MoveOutcome
{
    /// <summary>
    /// Everything was copied, verified and the originals removed.
    /// </summary>
    Moved,

    /// <summary>
    /// Refused before anything was copied; the reason says why.
    /// </summary>
    Refused,

    /// <summary>
    /// Copying or verifying failed. The partial copy was removed and the original is untouched.
    /// </summary>
    Failed,

    /// <summary>
    /// Cancelled before the originals were removed. The partial copy was removed and the
    /// original is untouched.
    /// </summary>
    Cancelled,

    /// <summary>
    /// The copy is complete and verified, but some originals could not be removed, so both
    /// copies of those exist.
    /// </summary>
    OriginalsLeft
}
