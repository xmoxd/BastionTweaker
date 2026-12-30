using Bastion.Core.Interfaces;

namespace Bastion.Tests.Doubles;

/// <summary>
/// The Windows region's currency a test sets; none unless it sets one.
/// </summary>
public sealed class FixedHomeRegion : IHomeRegion
{
    #region Properties
    public string? Currency { get; set; }
    #endregion

    #region Public Methods
    public string? CurrencyCode()
    {
        return Currency;
    }
    #endregion
}
