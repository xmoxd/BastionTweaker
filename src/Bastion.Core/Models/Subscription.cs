using Bastion.Core.Enums;

namespace Bastion.Core.Models;

/// <summary>
/// Something paid for again and again. <see cref="AnchorDay"/> is the day of the month
/// the charge belongs on, so a charge on the 31st moves to the 28th or 29th in February
/// and back to the 31st after. <see cref="PaymentMethod"/> is a label only, never a card
/// number. <see cref="VaultItemId"/> optionally points to the login kept in the vault.
/// </summary>
public sealed record Subscription
{
    #region Properties
    public Guid Id { get; init; } = Guid.NewGuid();

    public string Name { get; init; } = string.Empty;

    public decimal Amount { get; init; }

    public string Currency { get; init; } = "USD";

    public BillingCycle Cycle { get; init; } = BillingCycle.Monthly;

    public DateOnly NextDue { get; init; }

    public int AnchorDay { get; init; } = 1;

    public DateOnly? StartDate { get; init; }

    public SubscriptionStatus Status { get; init; } = SubscriptionStatus.Active;

    public DateOnly? TrialEndsOn { get; init; }

    /// <summary>
    /// The day it was cancelled. It stays until the paid period ends on
    /// <see cref="NextDue"/>, then expires.
    /// </summary>
    public DateOnly? CancelledOn { get; init; }

    /// <summary>
    /// The day it was paused, shown as "paused since". Cleared when it is resumed.
    /// </summary>
    public DateOnly? PausedOn { get; init; }

    public string Category { get; init; } = string.Empty;

    public string PaymentMethod { get; init; } = string.Empty;

    public bool RenewsAutomatically { get; init; } = true;

    /// <summary>
    /// Days before the charge to be reminded: any of 7, 3, 1 and 0 (the same day).
    /// </summary>
    public IReadOnlyList<int> Reminders { get; init; } = [3];

    public string ManageUrl { get; init; } = string.Empty;

    public string Notes { get; init; } = string.Empty;

    public Guid? VaultItemId { get; init; }

    public IReadOnlyList<SubscriptionPayment> Payments { get; init; } = [];

    public IReadOnlyList<SubscriptionPriceChange> PriceChanges { get; init; } = [];
    #endregion
}
