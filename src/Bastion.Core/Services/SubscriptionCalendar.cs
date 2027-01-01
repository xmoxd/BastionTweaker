using Bastion.Core.Enums;
using Bastion.Core.Models;

namespace Bastion.Core.Services;

/// <summary>
/// Lays subscriptions out on days for the calendar view. Days before a subscription's next
/// due date show what its payment history records, and with a day given for today also the
/// earlier charges its start date implies; from the next due date on, the charges its cycle
/// will bring. A free trial's first charge falls on its next due date, a
/// cancelled one shows the day it ends, and paused and expired ones show nothing to come.
/// </summary>
public static class SubscriptionCalendar
{
    #region Constants
    private const int MaximumSteps = 1_000;
    #endregion

    #region Static Methods
    public static IReadOnlyList<CalendarCharge> ChargesBetween(IEnumerable<Subscription> subscriptions, DateOnly first, DateOnly last, DateOnly? today = null)
    {
        List<CalendarCharge> charges = [];

        foreach (Subscription subscription in subscriptions)
        {
            foreach (SubscriptionPayment payment in subscription.Payments.Where(payment => payment.DueOn >= first && payment.DueOn <= last && payment.DueOn < subscription.NextDue))
                charges.Add(new CalendarCharge(payment.DueOn, subscription, payment.Kind == PaymentKind.Skipped ? ChargeKind.Skipped : ChargeKind.Paid, payment.Amount));

            if (today != null)
                charges.AddRange(PaymentHistory.Estimated(subscription, today.Value).Where(entry => entry.Day >= first && entry.Day <= last).Select(entry => new CalendarCharge(entry.Day, subscription, ChargeKind.Paid, entry.Amount)));

            AddComing(charges, subscription, first, last);
        }

        return [.. charges.OrderBy(charge => charge.Day).ThenBy(charge => charge.Subscription.Name, StringComparer.CurrentCultureIgnoreCase)];
    }

    private static void AddComing(List<CalendarCharge> charges, Subscription subscription, DateOnly first, DateOnly last)
    {
        if (subscription.Status == SubscriptionStatus.Cancelled)
        {
            if (subscription.NextDue >= first && subscription.NextDue <= last)
                charges.Add(new CalendarCharge(subscription.NextDue, subscription, ChargeKind.Ends, 0));

            return;
        }

        if (subscription.Status is not (SubscriptionStatus.Active or SubscriptionStatus.FreeTrial))
            return;

        DateOnly due = subscription.NextDue;
        ChargeKind kind = subscription.Status == SubscriptionStatus.FreeTrial ? ChargeKind.FirstCharge : ChargeKind.Renewal;

        for (int step = 0; due <= last && step < MaximumSteps; step++)
        {
            if (due >= first)
                charges.Add(new CalendarCharge(due, subscription, kind, subscription.Amount));

            if (!subscription.RenewsAutomatically)
                break;

            kind = ChargeKind.Renewal;
            due = CycleCalculator.Next(due, subscription.Cycle, subscription.AnchorDay);
        }
    }
    #endregion
}
