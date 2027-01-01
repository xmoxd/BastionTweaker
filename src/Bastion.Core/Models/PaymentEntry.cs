using Bastion.Core.Enums;

namespace Bastion.Core.Models;

/// <summary>
/// One line of the payment history across every subscription. <see cref="Day"/> is the day
/// it was paid: the day it was marked as paid, or the day it renewed.
/// </summary>
public sealed record PaymentEntry(DateOnly Day, Subscription Subscription, decimal Amount, string Currency, PaymentOrigin Origin);
