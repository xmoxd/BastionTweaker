using Bastion.Core.Models;
using Bastion.Core.Services;

namespace Bastion.Tests.Subscriptions;

/// <summary>
/// One total for subscriptions in several currencies: the home currency comes from the
/// Windows region when none was chosen, and currencies held at an official fixed rate to it
/// get that rate, so dollars add up in dirhams with nothing typed in. A typed rate wins, a
/// floating currency still needs one, and turning the home currency off keeps them apart.
/// </summary>
public sealed class HomeCurrencyTests
{
    #region Public Methods
    [Fact]
    public void CurrenciesHeldToTheSameCurrencyConvertAtTheOfficialRate()
    {
        Assert.Equal(3.6725m, CurrencyPegs.Rate("USD", "AED"));
        Assert.Equal(0.272294m, CurrencyPegs.Rate("AED", "USD"));
        Assert.Equal(1.021103m, CurrencyPegs.Rate("AED", "SAR"));
        Assert.Equal(655.957m, CurrencyPegs.Rate("EUR", "XOF"));
        Assert.Equal(1m, CurrencyPegs.Rate("GBP", "GBP"));
        Assert.Null(CurrencyPegs.Rate("EUR", "USD"));
        Assert.Null(CurrencyPegs.Rate("USD", "XOF"));
    }

    [Fact]
    public void WithNoHomeCurrencyChosenTheRegionsCurrencyIsUsedWithItsFixedRates()
    {
        SubscriptionBook book = new SubscriptionBook { Subscriptions = [Charge("Contoso Stream", "USD"), Charge("Northwind Music", "AED"), Charge("Adatum News", "EUR")] };

        SubscriptionBook settled = HomeCurrencies.Settle(book, "AED");

        Assert.Equal("AED", settled.HomeCurrency);
        Assert.Equal(3.6725m, Assert.Single(settled.Rates, rate => rate.Key == "USD").Value);
        Assert.False(settled.Rates.ContainsKey("EUR"));
        Assert.Same(book, HomeCurrencies.Settle(book, null));
    }

    [Fact]
    public void ATypedRateWinsAndTurningTheHomeCurrencyOffKeepsCurrenciesApart()
    {
        SubscriptionBook typed = new SubscriptionBook { HomeCurrency = "AED", Rates = new Dictionary<string, decimal> { ["USD"] = 3.7m }, Subscriptions = [Charge("Contoso Stream", "USD")] };
        Assert.Same(typed, HomeCurrencies.Settle(typed, "AED"));

        SubscriptionBook apart = new SubscriptionBook { KeepCurrenciesApart = true, Subscriptions = [Charge("Contoso Stream", "USD")] };
        SubscriptionBook settled = HomeCurrencies.Settle(apart, "AED");
        Assert.Null(settled.HomeCurrency);
        Assert.Empty(settled.Rates);

        SubscriptionBook chosen = HomeCurrencies.Settle(new SubscriptionBook { HomeCurrency = "SAR", Subscriptions = [Charge("Contoso Stream", "USD")] }, "AED");
        Assert.Equal(("SAR", 3.75m), (chosen.HomeCurrency, chosen.Rates["USD"]));
    }

    [Fact]
    public void TheFlagIsLeftOutOfTheFileUntilItIsSetAndReadBack()
    {
        string plain = System.Text.Encoding.UTF8.GetString(SubscriptionBookCodec.Serialize(new SubscriptionBook()));
        Assert.DoesNotContain("KeepCurrenciesApart", plain, StringComparison.Ordinal);

        byte[] apart = SubscriptionBookCodec.Serialize(new SubscriptionBook { KeepCurrenciesApart = true });
        Assert.True(SubscriptionBookCodec.Parse(apart, out string? problem)!.KeepCurrenciesApart, problem);
    }
    #endregion

    #region Static Methods
    private static Subscription Charge(string name, string currency)
    {
        return new Subscription { Id = Guid.NewGuid(), Name = name, Amount = 10m, Currency = currency, NextDue = new DateOnly(2027, 1, 12), AnchorDay = 12 };
    }
    #endregion
}
