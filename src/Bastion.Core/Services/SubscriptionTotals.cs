using Bastion.Core.Enums;
using Bastion.Core.Models;

namespace Bastion.Core.Services;

/// <summary>
/// Monthly and yearly totals for the active subscriptions. Every cycle is turned into
/// charges per year (a weekly charge is 52.18 a year, every 3 months is 4) so they add up
/// fairly. Totals stay per currency; a home-currency total uses only the rates the person
/// typed in.
/// </summary>
public static class SubscriptionTotals
{
    #region Constants
    private const int DueSoonDays = 7;
    #endregion

    #region Static Methods
    public static decimal Yearly(Subscription subscription)
    {
        return subscription.Amount * CycleCalculator.ChargesPerYear(subscription.Cycle);
    }

    public static decimal Monthly(Subscription subscription)
    {
        return Yearly(subscription) / 12m;
    }

    public static bool Counts(Subscription subscription)
    {
        return subscription.Status == SubscriptionStatus.Active;
    }

    public static SubscriptionSummary Summarise(SubscriptionBook book, DateOnly today)
    {
        List<Subscription> active = [.. book.Subscriptions.Where(Counts)];
        List<CurrencyTotal> perCurrency = [.. active
            .GroupBy(subscription => subscription.Currency, StringComparer.Ordinal)
            .Select(group => new CurrencyTotal(group.Key, Round(group.Sum(Monthly)), Round(group.Sum(Yearly)), group.Count()))
            .OrderByDescending(total => total.Count)
            .ThenBy(total => total.Currency, StringComparer.Ordinal)];

        decimal? homeMonthly = null;
        decimal? homeYearly = null;
        List<string> missing = [];

        if (SubscriptionRules.IsCurrencyCode(book.HomeCurrency))
        {
            decimal monthly = 0;
            decimal yearly = 0;

            foreach (CurrencyTotal total in perCurrency)
            {
                decimal? rate = RateFor(book, total.Currency);

                if (rate == null)
                {
                    missing.Add(total.Currency);
                    continue;
                }

                monthly += total.Monthly * rate.Value;
                yearly += total.Yearly * rate.Value;
            }

            homeMonthly = Round(monthly);
            homeYearly = Round(yearly);
        }

        int dueSoon = book.Subscriptions.Count(subscription => subscription.Status is SubscriptionStatus.Active or SubscriptionStatus.FreeTrial && SubscriptionLedger.DaysUntilDue(subscription, today) is >= 0 and <= DueSoonDays);
        return new SubscriptionSummary(perCurrency, homeMonthly, homeYearly, missing, dueSoon, active.Count);
    }

    /// <summary>
    /// Yearly spending per category in one currency, largest first.
    /// </summary>
    public static IReadOnlyList<(string Category, decimal Yearly)> ByCategory(IEnumerable<Subscription> subscriptions, string currency)
    {
        return [.. subscriptions
            .Where(subscription => Counts(subscription) && string.Equals(subscription.Currency, currency, StringComparison.Ordinal))
            .GroupBy(subscription => subscription.Category, StringComparer.CurrentCultureIgnoreCase)
            .Select(group => (group.Key, Round(group.Sum(Yearly))))
            .OrderByDescending(entry => entry.Item2)];
    }

    /// <summary>
    /// Every charge expected from today through the next <paramref name="days"/> days. A free
    /// trial's first charge falls on the day the trial ends.
    /// </summary>
    public static IReadOnlyList<(DateOnly Day, Subscription Subscription)> Upcoming(IEnumerable<Subscription> subscriptions, DateOnly today, int days)
    {
        DateOnly last = today.AddDays(days);
        List<(DateOnly Day, Subscription Subscription)> charges = [];

        foreach (Subscription subscription in subscriptions.Where(item => item.Status is SubscriptionStatus.Active or SubscriptionStatus.FreeTrial))
        {
            DateOnly due = CycleCalculator.FirstOnOrAfter(subscription.NextDue, subscription.Cycle, subscription.AnchorDay, today);

            for (int step = 0; due <= last && step < 400; step++)
            {
                if (subscription.Status == SubscriptionStatus.Active || subscription.TrialEndsOn == null || due >= subscription.TrialEndsOn)
                    charges.Add((due, subscription));

                if (!subscription.RenewsAutomatically)
                    break;

                due = CycleCalculator.Next(due, subscription.Cycle, subscription.AnchorDay);
            }
        }

        return [.. charges.OrderBy(charge => charge.Day).ThenBy(charge => charge.Subscription.Name, StringComparer.CurrentCultureIgnoreCase)];
    }

    public static IReadOnlyList<Subscription> Sort(IEnumerable<Subscription> subscriptions, SubscriptionSort sort)
    {
        return sort switch
        {
            SubscriptionSort.Amount => [.. subscriptions.OrderByDescending(Monthly).ThenBy(item => item.Name, StringComparer.CurrentCultureIgnoreCase)],
            SubscriptionSort.Name => [.. subscriptions.OrderBy(item => item.Name, StringComparer.CurrentCultureIgnoreCase)],
            _ => [.. subscriptions.OrderBy(item => item.Status is SubscriptionStatus.Cancelled or SubscriptionStatus.Expired).ThenBy(item => item.NextDue).ThenBy(item => item.Name, StringComparer.CurrentCultureIgnoreCase)]
        };
    }

    private static decimal? RateFor(SubscriptionBook book, string currency)
    {
        if (string.Equals(currency, book.HomeCurrency, StringComparison.Ordinal))
            return 1m;

        return book.Rates.TryGetValue(currency, out decimal rate) && rate > 0 ? rate : null;
    }

    private static decimal Round(decimal value)
    {
        return decimal.Round(value, 2, MidpointRounding.AwayFromZero);
    }
    #endregion
}
