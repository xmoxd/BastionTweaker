namespace Bastion.Core.Interfaces;

/// <summary>
/// The currency of the country or region chosen in Windows settings, such as AED for the
/// United Arab Emirates; null when Windows does not say.
/// </summary>
public interface IHomeRegion
{
    public string? CurrencyCode();
}
