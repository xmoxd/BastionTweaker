using System.Globalization;
using System.Runtime.InteropServices;
using Bastion.Core.Interfaces;
using Windows.System.UserProfile;

namespace Bastion.Windows.Subscriptions;

/// <summary>
/// Reads the "Country or region" from Windows settings, not the display language: a person
/// in the United Arab Emirates who uses Windows in English (United States) still gets AED.
/// </summary>
public sealed class WindowsHomeRegion : IHomeRegion
{
    #region Interface Implementations
    public string? CurrencyCode()
    {
        try
        {
            string region = GlobalizationPreferences.HomeGeographicRegion;

            if (string.IsNullOrWhiteSpace(region))
                return null;

            return new RegionInfo(region).ISOCurrencySymbol;
        }
        catch (Exception exception) when (exception is ArgumentException || exception is COMException || exception is InvalidOperationException)
        {
            return null;
        }
    }
    #endregion
}
