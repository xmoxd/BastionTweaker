using Bastion.Core.Enums;

namespace Bastion.Core.Models;

/// <summary>
/// One charge in a subscription's history: paid, skipped, or renewed on its own.
/// <see cref="DueOn"/> is the charge's date, <see cref="RecordedOn"/> the day it was noted.
/// </summary>
public sealed record SubscriptionPayment(DateOnly DueOn, DateOnly RecordedOn, decimal Amount, string Currency, PaymentKind Kind);
