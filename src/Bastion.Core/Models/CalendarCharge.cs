using Bastion.Core.Enums;

namespace Bastion.Core.Models;

/// <summary>
/// One subscription event on one day: a charge to come, a trial's first charge, the end of
/// a cancelled subscription, or a charge already recorded.
/// </summary>
public sealed record CalendarCharge(DateOnly Day, Subscription Subscription, ChargeKind Kind, decimal Amount);
