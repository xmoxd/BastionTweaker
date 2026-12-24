using Bastion.Core.Enums;
using Bastion.Core.Models;

namespace Bastion.Core.Services;

/// <summary>
/// Which reminders to show and when: each subscription's chosen days before a charge or
/// a trial's end, and for the vault 30, 7 and 1 days before items expire, counted
/// together so no item's name ever reaches a notification.
/// </summary>
public static class ReminderPlanner
{
    #region Static Fields
    private static readonly int[] vaultThresholds = [30, 7, 1];
    #endregion

    #region Static Methods
    public static List<PlannedReminder> Plan(IEnumerable<Subscription> subscriptions, IEnumerable<DateOnly> vaultExpiries, DateOnly today, int days)
    {
        DateOnly last = today.AddDays(days);
        List<PlannedReminder> reminders = [];

        foreach (Subscription subscription in subscriptions)
        {
            if (subscription.Status == SubscriptionStatus.FreeTrial && subscription.TrialEndsOn != null)
            {
                AddFor(reminders, subscription, subscription.TrialEndsOn.Value, ReminderKind.TrialEnd, today, last);
                continue;
            }

            if (subscription.Status != SubscriptionStatus.Active)
                continue;

            DateOnly due = CycleCalculator.FirstOnOrAfter(subscription.NextDue, subscription.Cycle, subscription.AnchorDay, today);

            for (int step = 0; due <= last.AddDays(7) && step < 400; step++)
            {
                AddFor(reminders, subscription, due, ReminderKind.Renewal, today, last);

                if (!subscription.RenewsAutomatically)
                    break;

                due = CycleCalculator.Next(due, subscription.Cycle, subscription.AnchorDay);
            }
        }

        List<DateOnly> expiries = [.. vaultExpiries];

        foreach (int threshold in vaultThresholds)
        {
            foreach (IGrouping<DateOnly, DateOnly> group in expiries.GroupBy(expiry => expiry.AddDays(-threshold)))
            {
                if (group.Key < today || group.Key > last)
                    continue;

                reminders.Add(new PlannedReminder($"vault-{group.Key:yyyyMMdd}-{threshold}", group.Key, ReminderKind.VaultExpiry, group.Key.AddDays(threshold), threshold, string.Empty, 0, string.Empty, group.Count()));
            }
        }

        return [.. reminders.OrderBy(reminder => reminder.ShowOn).ThenBy(reminder => reminder.Id, StringComparer.Ordinal)];
    }

    private static void AddFor(List<PlannedReminder> reminders, Subscription subscription, DateOnly due, ReminderKind kind, DateOnly today, DateOnly last)
    {
        foreach (int daysBefore in subscription.Reminders)
        {
            DateOnly showOn = due.AddDays(-daysBefore);

            if (showOn < today || showOn > last)
                continue;

            reminders.Add(new PlannedReminder($"{subscription.Id:N}-{due:yyyyMMdd}-{daysBefore}", showOn, kind, due, daysBefore, subscription.Name, subscription.Amount, subscription.Currency, 1, subscription.PaymentMethod ?? string.Empty));
        }
    }
    #endregion
}
