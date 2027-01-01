namespace Bastion.Core.Enums;

/// <summary>
/// How Bastion knows about a payment in the history.
/// </summary>
public enum PaymentOrigin
{
    /// <summary>
    /// The person marked it as paid.
    /// </summary>
    Paid,

    /// <summary>
    /// It renewed on its own, and its day has passed.
    /// </summary>
    Renewed,

    /// <summary>
    /// It renews on its own today.
    /// </summary>
    Today,

    /// <summary>
    /// It was due before the subscription was added to Bastion, worked out from its start
    /// date and billing cycle.
    /// </summary>
    Estimated,

    /// <summary>
    /// The person skipped it, so nothing was paid.
    /// </summary>
    Skipped
}
