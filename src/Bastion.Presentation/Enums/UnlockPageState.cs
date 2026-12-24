namespace Bastion.Presentation.Enums;

/// <summary>
/// What the Locked files page shows, as the Figma Locked files frames do.
/// </summary>
public enum UnlockPageState
{
    NothingChosen,
    Checking,
    NothingHolding,
    Held,
    Refused,

    /// <summary>
    /// The search for holders ran out of time or failed and found nothing; deleting is
    /// still offered.
    /// </summary>
    Incomplete
}
