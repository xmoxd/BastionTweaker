using System.Globalization;
using Bastion.Core.Enums;
using Bastion.Core.Models;
using Bastion.Presentation.Constants;

namespace Bastion.Presentation.Services;

/// <summary>
/// The words the Subscriptions page uses for amounts, cycles, statuses and due dates, so
/// the list, the calendar, the detail and the reminders all say the same thing the same way.
/// </summary>
public sealed class SubscriptionText
{
    #region Fields
    private readonly DisplayFormatter formatter;
    #endregion

    public SubscriptionText(DisplayFormatter formatter)
    {
        this.formatter = formatter;
    }

    #region Properties
    public DisplayFormatter Formatter
    {
        get
        {
            return formatter;
        }
    }
    #endregion

    #region Public Methods
    /// <summary>
    /// An amount with its currency, such as "12.99 USD".
    /// </summary>
    public string Amount(decimal amount, string currency)
    {
        return formatter.Format(StringKeys.SubscriptionsAmount, amount.ToString("N2", CultureInfo.CurrentCulture), currency);
    }

    /// <summary>
    /// Amounts in several currencies joined into one phrase, such as "12.99 USD and 30.50 EUR".
    /// </summary>
    public string Amounts(IEnumerable<(decimal Amount, string Currency)> amounts)
    {
        return JoinAnd([.. amounts.Select(entry => Amount(entry.Amount, entry.Currency))]);
    }

    /// <summary>
    /// The cycle as the list shows it: "Monthly", "Every 3 months".
    /// </summary>
    public string CycleLabel(BillingCycle cycle)
    {
        if (cycle == BillingCycle.Quarterly)
            return formatter.GetString(StringKeys.SubscriptionsCycleChoiceQuarterly);

        if (cycle.Every == 1)
        {
            return formatter.GetString(cycle.Unit switch
            {
                CycleUnit.Day => StringKeys.SubscriptionsCycleDaily,
                CycleUnit.Week => StringKeys.SubscriptionsCycleWeekly,
                CycleUnit.Month => StringKeys.SubscriptionsCycleMonthly,
                _ => StringKeys.SubscriptionsCycleYearly
            });
        }

        return formatter.Format(cycle.Unit switch
        {
            CycleUnit.Day => StringKeys.SubscriptionsCycleEveryDays,
            CycleUnit.Week => StringKeys.SubscriptionsCycleEveryWeeks,
            CycleUnit.Month => StringKeys.SubscriptionsCycleEveryMonths,
            _ => StringKeys.SubscriptionsCycleEveryYears
        }, cycle.Every);
    }

    /// <summary>
    /// The cycle inside a sentence: "every month", "every 3 months".
    /// </summary>
    public string EveryPhrase(BillingCycle cycle)
    {
        if (cycle.Every == 1)
        {
            return formatter.GetString(cycle.Unit switch
            {
                CycleUnit.Day => StringKeys.SubscriptionsEveryDay,
                CycleUnit.Week => StringKeys.SubscriptionsEveryWeek,
                CycleUnit.Month => StringKeys.SubscriptionsEveryMonth,
                _ => StringKeys.SubscriptionsEveryYear
            });
        }

        return formatter.Format(cycle.Unit switch
        {
            CycleUnit.Day => StringKeys.SubscriptionsEveryDays,
            CycleUnit.Week => StringKeys.SubscriptionsEveryWeeks,
            CycleUnit.Month => StringKeys.SubscriptionsEveryMonths,
            _ => StringKeys.SubscriptionsEveryYears
        }, cycle.Every);
    }

    /// <summary>
    /// The amount and how often it is charged: "12.99 USD a month", "24.00 EUR every 3 months".
    /// </summary>
    public string AmountPerCycle(decimal amount, string currency, BillingCycle cycle)
    {
        string money = Amount(amount, currency);

        if (cycle.Every != 1)
            return formatter.Format(StringKeys.SubscriptionsPerEvery, money, EveryPhrase(cycle));

        return formatter.Format(cycle.Unit switch
        {
            CycleUnit.Day => StringKeys.SubscriptionsPerDay,
            CycleUnit.Week => StringKeys.SubscriptionsPerWeek,
            CycleUnit.Month => StringKeys.SubscriptionsPerMonth,
            _ => StringKeys.SubscriptionsPerYear
        }, money);
    }

    public string Status(SubscriptionStatus status)
    {
        return formatter.GetString(status switch
        {
            SubscriptionStatus.FreeTrial => StringKeys.SubscriptionsStatusFreeTrial,
            SubscriptionStatus.Paused => StringKeys.SubscriptionsStatusPaused,
            SubscriptionStatus.Cancelled => StringKeys.SubscriptionsStatusCancelled,
            SubscriptionStatus.Expired => StringKeys.SubscriptionsStatusExpired,
            _ => StringKeys.SubscriptionsStatusActive
        });
    }

    public string Date(DateOnly date)
    {
        return formatter.FormatLongDate(date);
    }

    public string DayMonth(DateOnly date)
    {
        return date.ToString(formatter.GetString(StringKeys.SubscriptionsFormatDayMonth), CultureInfo.CurrentCulture);
    }

    /// <summary>
    /// How far away a day is: "today", "tomorrow", "in 5 days", "was due 2 days ago".
    /// </summary>
    public string InDays(int days)
    {
        if (days < 0)
            return formatter.FormatPlural(-days, StringKeys.SubscriptionsOverdueOne, StringKeys.SubscriptionsOverdue, -days);

        return Pick(days, StringKeys.SubscriptionsDueToday, StringKeys.SubscriptionsDueTomorrow, StringKeys.SubscriptionsDueInDays);
    }

    /// <summary>
    /// The short label the list shows beside the date, which depends on the status.
    /// </summary>
    public string DueLabel(Subscription subscription, DateOnly today)
    {
        int days = subscription.NextDue.DayNumber - today.DayNumber;

        switch (subscription.Status)
        {
            case SubscriptionStatus.FreeTrial:
                int trialDays = (subscription.TrialEndsOn ?? subscription.NextDue).DayNumber - today.DayNumber;
                return trialDays < 0 ? InDays(trialDays) : Pick(trialDays, StringKeys.SubscriptionsTrialEndsToday, StringKeys.SubscriptionsTrialEndsTomorrow, StringKeys.SubscriptionsTrialEndsInDays);
            case SubscriptionStatus.Paused:
                return subscription.PausedOn == null ? formatter.GetString(StringKeys.SubscriptionsPausedNoDate) : formatter.Format(StringKeys.SubscriptionsPausedSince, DayMonth(subscription.PausedOn.Value));
            case SubscriptionStatus.Cancelled:
                return days < 0 ? InDays(days) : Pick(days, StringKeys.SubscriptionsEndsToday, StringKeys.SubscriptionsEndsTomorrow, StringKeys.SubscriptionsEndsInDays);
            case SubscriptionStatus.Expired:
                if (days > 0)
                    return formatter.GetString(StringKeys.SubscriptionsExpiredNoDate);

                return days == 0 ? formatter.GetString(StringKeys.SubscriptionsExpiredToday) : formatter.FormatPlural(-days, StringKeys.SubscriptionsExpiredDaysAgoOne, StringKeys.SubscriptionsExpiredDaysAgo, -days);
            default:
                return InDays(days);
        }
    }

    /// <summary>
    /// The date the list shows: the next due date, or a dash for a paused subscription.
    /// </summary>
    public string DueDate(Subscription subscription)
    {
        return subscription.Status == SubscriptionStatus.Paused ? formatter.GetString(StringKeys.SubscriptionsNoDate) : Date(subscription.NextDue);
    }

    /// <summary>
    /// The reminder timing in words: "3 days and 1 day before", "7 days before and on the day".
    /// </summary>
    public string Reminders(IReadOnlyList<int> reminders)
    {
        List<int> before = [.. reminders.Where(days => days > 0).OrderByDescending(days => days)];
        bool onTheDay = reminders.Contains(0);

        if (before.Count == 0)
            return formatter.GetString(onTheDay ? StringKeys.SubscriptionsRemindersOnTheDay : StringKeys.SubscriptionsRemindersNone);

        string days = JoinAnd([.. before.Select(count => formatter.FormatPlural(count, StringKeys.SubscriptionsDaysOne, StringKeys.SubscriptionsDays, count))]);
        return formatter.Format(onTheDay ? StringKeys.SubscriptionsRemindersBeforeAndOnTheDay : StringKeys.SubscriptionsRemindersBefore, days);
    }

    /// <summary>
    /// Joins items as a sentence does: "a", "a and b", "a, b and c".
    /// </summary>
    public string JoinAnd(IReadOnlyList<string> items)
    {
        if (items.Count == 0)
            return string.Empty;

        string joined = items[0];

        for (int index = 1; index < items.Count; index++)
            joined = formatter.Format(index == items.Count - 1 ? StringKeys.SubscriptionsAnd : StringKeys.SubscriptionsComma, joined, items[index]);

        return joined;
    }

    /// <summary>
    /// Joins short facts with a middle dot: "PayPal · renews automatically".
    /// </summary>
    public string JoinFacts(IEnumerable<string> items)
    {
        string joined = string.Empty;

        foreach (string item in items.Where(item => item.Length > 0))
            joined = joined.Length == 0 ? item : formatter.Format(StringKeys.SubscriptionsSeparator, joined, item);

        return joined;
    }
    #endregion

    #region Private Methods
    private string Pick(int days, string todayKey, string tomorrowKey, string otherKey)
    {
        if (days <= 0)
            return formatter.GetString(todayKey);

        return days == 1 ? formatter.GetString(tomorrowKey) : formatter.Format(otherKey, days);
    }
    #endregion

    #region Static Methods
    /// <summary>
    /// Totals each currency of a set of charges, the most used currency first.
    /// </summary>
    public static IReadOnlyList<(decimal Amount, string Currency)> SumByCurrency(IEnumerable<(decimal Amount, string Currency)> amounts)
    {
        return [.. amounts
            .GroupBy(entry => entry.Currency, StringComparer.Ordinal)
            .OrderByDescending(group => group.Count())
            .ThenBy(group => group.Key, StringComparer.Ordinal)
            .Select(group => (group.Sum(entry => entry.Amount), group.Key))];
    }

    /// <summary>
    /// The first letter of a name, shown where the category has no icon.
    /// </summary>
    public static string Initial(string name)
    {
        string trimmed = name.Trim();
        return trimmed.Length == 0 ? "?" : char.ToUpper(trimmed[0], CultureInfo.CurrentCulture).ToString();
    }

    /// <summary>
    /// The icon for a category Bastion knows, or an empty text when the initial is shown instead.
    /// </summary>
    public static string GlyphOf(string category)
    {
        string name = category.Trim().ToLowerInvariant();
        return name switch
        {
            "entertainment" or "video" or "streaming" => "\uE714",
            "music" or "audio" => "\uE8D6",
            "cloud and software" or "cloud" or "software" or "storage" => "\uE753",
            "games" or "gaming" => "\uE7FC",
            "shopping" => "\uE719",
            _ => string.Empty
        };
    }
    #endregion
}
