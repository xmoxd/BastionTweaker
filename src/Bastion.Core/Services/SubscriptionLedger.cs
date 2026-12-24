using Bastion.Core.Enums;
using Bastion.Core.Models;

namespace Bastion.Core.Services;

/// <summary>
/// The actions on a subscription. Each returns the changed copy; the original is left as
/// it was. "Mark as paid" and "Skip this charge" add to the payment history and move the
/// next due date on by one cycle. Changing the amount records a price change. "Cancel"
/// keeps the subscription until the end of the period already paid for.
/// </summary>
public static class SubscriptionLedger
{
    #region Constants
    private const int MaximumCatchUp = 1_000;
    #endregion

    #region Static Methods
    public static Subscription MarkPaid(Subscription subscription, DateOnly today)
    {
        return Advance(subscription, today, PaymentKind.Paid);
    }

    public static Subscription Skip(Subscription subscription, DateOnly today)
    {
        return Advance(subscription, today, PaymentKind.Skipped);
    }

    public static Subscription Cancel(Subscription subscription, DateOnly today)
    {
        return subscription with { Status = SubscriptionStatus.Cancelled, CancelledOn = today, RenewsAutomatically = false };
    }

    /// <summary>
    /// Moves a subscription to another status. Cancelling keeps it until the paid period
    /// ends; pausing records the day; resuming a paused one clears that day and, when its
    /// due date has gone by while paused, moves the date to the next one from today
    /// without recording charges for the paused time.
    /// </summary>
    public static Subscription ChangeStatus(Subscription subscription, SubscriptionStatus status, DateOnly today)
    {
        if (status == subscription.Status)
            return subscription;

        if (status == SubscriptionStatus.Cancelled)
            return Cancel(subscription, today);

        if (status == SubscriptionStatus.Paused)
            return subscription with { Status = SubscriptionStatus.Paused, PausedOn = today };

        Subscription changed = subscription with { Status = status, PausedOn = null, CancelledOn = status == SubscriptionStatus.Expired ? subscription.CancelledOn : null };

        if (subscription.Status == SubscriptionStatus.Paused && changed.NextDue < today)
            changed = changed with { NextDue = CycleCalculator.FirstOnOrAfter(changed.NextDue, changed.Cycle, changed.AnchorDay, today) };

        return changed;
    }

    public static Subscription ChangeAmount(Subscription subscription, decimal amount, DateOnly today)
    {
        if (amount == subscription.Amount)
            return subscription;

        return subscription with { Amount = amount, PriceChanges = [.. subscription.PriceChanges, new SubscriptionPriceChange(today, subscription.Amount, amount)] };
    }

    /// <summary>
    /// Brings a subscription up to <paramref name="today"/>: a charge that renews on its
    /// own and whose day has passed is recorded as renewed and the next one is set; a
    /// trial that ended becomes active or expires; a cancelled one expires once its paid
    /// period is over. A paused one, or one that does not renew on its own, waits.
    /// </summary>
    public static Subscription Refresh(Subscription subscription, DateOnly today)
    {
        Subscription current = subscription;

        if (current.Status == SubscriptionStatus.FreeTrial && current.TrialEndsOn != null && current.TrialEndsOn < today)
            current = current with { Status = current.RenewsAutomatically ? SubscriptionStatus.Active : SubscriptionStatus.Expired };

        if (current.Status == SubscriptionStatus.Cancelled && current.NextDue <= today)
            return current with { Status = SubscriptionStatus.Expired };

        if (current.Status != SubscriptionStatus.Active || !current.RenewsAutomatically)
            return current;

        List<SubscriptionPayment> renewed = [];
        DateOnly due = current.NextDue;

        for (int step = 0; due < today && step < MaximumCatchUp; step++)
        {
            renewed.Add(new SubscriptionPayment(due, today, current.Amount, current.Currency, PaymentKind.Renewed));
            due = CycleCalculator.Next(due, current.Cycle, current.AnchorDay);
        }

        if (renewed.Count == 0)
            return current;

        return current with { NextDue = due, Payments = Trim([.. current.Payments, .. renewed]) };
    }

    public static IReadOnlyList<Subscription> RefreshAll(IReadOnlyList<Subscription> subscriptions, DateOnly today)
    {
        return [.. subscriptions.Select(subscription => Refresh(subscription, today))];
    }

    /// <summary>
    /// Whole days from today to the next charge; negative when it is overdue.
    /// </summary>
    public static int DaysUntilDue(Subscription subscription, DateOnly today)
    {
        return subscription.NextDue.DayNumber - today.DayNumber;
    }

    private static Subscription Advance(Subscription subscription, DateOnly today, PaymentKind kind)
    {
        SubscriptionPayment payment = new SubscriptionPayment(subscription.NextDue, today, kind == PaymentKind.Skipped ? 0 : subscription.Amount, subscription.Currency, kind);
        DateOnly next = CycleCalculator.Next(subscription.NextDue, subscription.Cycle, subscription.AnchorDay);
        return subscription with { NextDue = next, Payments = Trim([.. subscription.Payments, payment]) };
    }

    private static List<SubscriptionPayment> Trim(List<SubscriptionPayment> payments)
    {
        return payments.Count <= SubscriptionRules.MaximumHistory ? payments : payments[^SubscriptionRules.MaximumHistory..];
    }
    #endregion
}
