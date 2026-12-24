namespace Bastion.Core.Models;

/// <summary>
/// The figures at the top of the Subscriptions page. Totals are per currency; the home
/// currency figures are there only when a home currency is set, and leave out currencies
/// with no rate, which <see cref="MissingRates"/> names.
/// </summary>
public sealed record SubscriptionSummary(IReadOnlyList<CurrencyTotal> PerCurrency, decimal? HomeMonthly, decimal? HomeYearly, IReadOnlyList<string> MissingRates, int DueWithinSevenDays, int ActiveCount);
