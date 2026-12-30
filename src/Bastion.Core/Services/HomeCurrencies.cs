using Bastion.Core.Models;

namespace Bastion.Core.Services;

/// <summary>
/// Settles the currency the totals are shown in. A person who never chose one gets the
/// currency of their Windows region, unless they chose to keep currencies apart. Every other
/// currency in use that is held at an official fixed rate to the home currency gets that
/// rate, so a dirham home with dollar subscriptions adds up with nothing typed in. Rates the
/// person typed always win.
/// </summary>
public static class HomeCurrencies
{
    #region Static Methods
    public static SubscriptionBook Settle(SubscriptionBook book, string? regionCurrency)
    {
        string? home = book.HomeCurrency;

        if (home == null && !book.KeepCurrenciesApart && regionCurrency != null && SubscriptionRules.IsCurrencyCode(regionCurrency))
            home = regionCurrency;

        if (home == null)
            return book;

        Dictionary<string, decimal> rates = new Dictionary<string, decimal>(book.Rates, StringComparer.Ordinal);
        bool added = false;

        foreach (string currency in book.Subscriptions.Select(subscription => subscription.Currency).Distinct(StringComparer.Ordinal))
        {
            if (string.Equals(currency, home, StringComparison.Ordinal) || rates.ContainsKey(currency))
                continue;

            decimal? fixedRate = CurrencyPegs.Rate(currency, home);

            if (fixedRate == null)
                continue;

            rates[currency] = fixedRate.Value;
            added = true;
        }

        if (!added && string.Equals(home, book.HomeCurrency, StringComparison.Ordinal))
            return book;

        return book with { HomeCurrency = home, Rates = rates };
    }
    #endregion
}
