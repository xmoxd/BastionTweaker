namespace Bastion.Core.Enums;

/// <summary>
/// What happens to a subscription on a day of the calendar.
/// </summary>
public enum ChargeKind
{
    /// <summary>
    /// An expected charge.
    /// </summary>
    Renewal,

    /// <summary>
    /// The free trial ends and the first charge is due.
    /// </summary>
    FirstCharge,

    /// <summary>
    /// A cancelled subscription reaches the end of the period already paid for.
    /// </summary>
    Ends,

    /// <summary>
    /// A charge already recorded as paid or renewed.
    /// </summary>
    Paid,

    /// <summary>
    /// A charge recorded as skipped.
    /// </summary>
    Skipped
}
