using System.Globalization;
using System.Text.RegularExpressions;

namespace Bastion.EndToEnd.Ui;

/// <summary>
/// Reads the number out of a text the app shows, such as "45 GB free" or "1,284".
/// </summary>
public static partial class ShownNumbers
{
    #region Static Methods
    public static double? First(string text)
    {
        Match match = NumberPattern().Match(text);

        if (!match.Success)
            return null;

        return double.Parse(match.Value, NumberStyles.AllowThousands | NumberStyles.AllowDecimalPoint, CultureInfo.CurrentCulture);
    }

    [GeneratedRegex(@"\d[\d,]*(\.\d+)?")]
    private static partial Regex NumberPattern();
    #endregion
}
