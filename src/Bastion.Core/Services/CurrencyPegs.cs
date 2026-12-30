namespace Bastion.Core.Services;

/// <summary>
/// Official fixed exchange rates. Some currencies are held at a set rate to the US dollar
/// (the UAE dirham at 3.6725, the Saudi riyal at 3.75) or to the euro (the West and Central
/// African CFA francs at 655.957), so a rate between two of them is known without fetching
/// anything. Currencies that float, such as the euro against the dollar, have no rate here.
/// </summary>
public static class CurrencyPegs
{
    #region Constants
    private const int RateDecimals = 6;
    #endregion

    #region Static Fields
    /// <summary>
    /// Units of each currency for one US dollar.
    /// </summary>
    private static readonly Dictionary<string, decimal> perDollar = new Dictionary<string, decimal>(StringComparer.Ordinal)
    {
        ["USD"] = 1m,
        ["AED"] = 3.6725m,
        ["SAR"] = 3.75m,
        ["QAR"] = 3.64m,
        ["OMR"] = 0.3845m,
        ["BHD"] = 0.376m,
        ["JOD"] = 0.709m,
        ["PAB"] = 1m,
        ["BSD"] = 1m,
        ["BMD"] = 1m,
        ["BZD"] = 2m,
        ["BBD"] = 2m,
        ["XCD"] = 2.7m,
        ["AWG"] = 1.79m,
        ["DJF"] = 177.721m,
        ["ERN"] = 15m
    };

    /// <summary>
    /// Units of each currency for one euro.
    /// </summary>
    private static readonly Dictionary<string, decimal> perEuro = new Dictionary<string, decimal>(StringComparer.Ordinal)
    {
        ["EUR"] = 1m,
        ["XOF"] = 655.957m,
        ["XAF"] = 655.957m,
        ["KMF"] = 491.96775m,
        ["CVE"] = 110.265m,
        ["BAM"] = 1.95583m
    };
    #endregion

    #region Static Methods
    /// <summary>
    /// Units of <paramref name="to"/> for one unit of <paramref name="from"/>, when both are
    /// held to the same currency; null otherwise.
    /// </summary>
    public static decimal? Rate(string from, string to)
    {
        if (string.Equals(from, to, StringComparison.Ordinal))
            return 1m;

        decimal? rate = Between(perDollar, from, to);
        return rate ?? Between(perEuro, from, to);
    }

    private static decimal? Between(Dictionary<string, decimal> table, string from, string to)
    {
        if (!table.TryGetValue(from, out decimal fromUnits) || !table.TryGetValue(to, out decimal toUnits))
            return null;

        return decimal.Round(toUnits / fromUnits, RateDecimals, MidpointRounding.AwayFromZero);
    }
    #endregion
}
