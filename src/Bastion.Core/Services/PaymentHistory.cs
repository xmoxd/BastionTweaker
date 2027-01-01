using Bastion.Core.Enums;
using Bastion.Core.Models;

namespace Bastion.Core.Services;

/// <summary>
/// Everything paid so far, across every subscription, newest first. Recorded payments come
/// from each subscription's own history. A charge that renews on its own today counts as
/// today's. Charges from before a subscription was added to Bastion are worked out from its
/// start date, billing cycle and price changes, and are marked as estimated.
/// </summary>
public static class PaymentHistory
{
    #region Constants
    private const int MaximumSteps = 2_000;
    #endregion

    #region Static Methods
    public static IReadOnlyList<PaymentEntry> Entries(IEnumerable<Subscription> subscriptions, DateOnly today)
    {
        List<PaymentEntry> entries = [];

        foreach (Subscription subscription in subscriptions)
        {
            foreach (SubscriptionPayment payment in subscription.Payments)
                entries.Add(new PaymentEntry(payment.Kind == PaymentKind.Paid ? payment.RecordedOn : payment.DueOn, subscription, payment.Amount, payment.Currency, OriginOf(payment.Kind)));

            if (RenewsToday(subscription, today))
                entries.Add(new PaymentEntry(today, subscription, subscription.Amount, subscription.Currency, PaymentOrigin.Today));

            entries.AddRange(Estimated(subscription, today));
        }

        return [.. entries.OrderByDescending(entry => entry.Day).ThenBy(entry => entry.Subscription.Name, StringComparer.CurrentCultureIgnoreCase)];
    }

    /// <summary>
    /// The charges that do not renew on their own and are due today or overdue, oldest first:
    /// Bastion cannot know whether they were paid until the person says so.
    /// </summary>
    public static IReadOnlyList<Subscription> Waiting(IEnumerable<Subscription> subscriptions, DateOnly today)
    {
        return [.. subscriptions
            .Where(subscription => subscription.Status == SubscriptionStatus.Active && !subscription.RenewsAutomatically && subscription.NextDue <= today)
            .OrderBy(subscription => subscription.NextDue)
            .ThenBy(subscription => subscription.Name, StringComparer.CurrentCultureIgnoreCase)];
    }

    /// <summary>
    /// The charges between the start date, or the end of the free trial, and the first one
    /// Bastion has a record of. Empty without a start date.
    /// </summary>
    public static IReadOnlyList<PaymentEntry> Estimated(Subscription subscription, DateOnly today)
    {
        if (subscription.StartDate == null || subscription.Status == SubscriptionStatus.FreeTrial)
            return [];

        DateOnly first = subscription.TrialEndsOn > subscription.StartDate ? subscription.TrialEndsOn.Value : subscription.StartDate.Value;
        DateOnly known = subscription.Payments.Count == 0 ? subscription.NextDue : subscription.Payments.Min(payment => payment.DueOn);
        List<PaymentEntry> entries = [];
        DateOnly due = CycleCalculator.Previous(known, subscription.Cycle, subscription.AnchorDay);

        for (int step = 0; due >= first && step < MaximumSteps; step++)
        {
            if (due < today && (subscription.PausedOn == null || due < subscription.PausedOn))
                entries.Add(new PaymentEntry(due, subscription, AmountOn(subscription, due), subscription.Currency, PaymentOrigin.Estimated));

            due = CycleCalculator.Previous(due, subscription.Cycle, subscription.AnchorDay);
        }

        return entries;
    }

    private static bool RenewsToday(Subscription subscription, DateOnly today)
    {
        return subscription.Status is SubscriptionStatus.Active or SubscriptionStatus.FreeTrial && subscription.RenewsAutomatically && subscription.NextDue == today;
    }

    /// <summary>
    /// The price on a past day: what the first price change after it changed from.
    /// </summary>
    private static decimal AmountOn(Subscription subscription, DateOnly day)
    {
        SubscriptionPriceChange? next = subscription.PriceChanges.Where(change => change.ChangedOn > day).MinBy(change => change.ChangedOn);
        return next == null ? subscription.Amount : next.From;
    }

    private static PaymentOrigin OriginOf(PaymentKind kind)
    {
        return kind switch
        {
            PaymentKind.Skipped => PaymentOrigin.Skipped,
            PaymentKind.Renewed => PaymentOrigin.Renewed,
            _ => PaymentOrigin.Paid
        };
    }
    #endregion
}
