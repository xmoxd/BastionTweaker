using System.Text.RegularExpressions;

namespace Bastion.Core.Services;

/// <summary>
/// Refuses text that holds what looks like a whole payment card number: 13 to 19 digits,
/// alone or grouped with spaces or dashes, that pass the Luhn check every card number
/// passes. "Visa ending 4242" or "Work card" are fine.
/// </summary>
public static partial class CardNumberGuard
{
    #region Constants
    private const int MinimumDigits = 13;
    private const int MaximumDigits = 19;
    #endregion

    #region Static Methods
    public static bool LooksLikeCardNumber(string text)
    {
        foreach (Match match in DigitRun().Matches(text))
        {
            string digits = string.Concat(match.Value.Where(char.IsAsciiDigit));

            if (digits.Length is >= MinimumDigits and <= MaximumDigits && PassesLuhn(digits))
                return true;
        }

        return false;
    }

    public static bool PassesLuhn(string digits)
    {
        int sum = 0;
        bool doubleIt = false;

        for (int index = digits.Length - 1; index >= 0; index--)
        {
            int digit = digits[index] - '0';

            if (doubleIt)
            {
                digit *= 2;

                if (digit > 9)
                    digit -= 9;
            }

            sum += digit;
            doubleIt = !doubleIt;
        }

        return sum % 10 == 0;
    }

    [GeneratedRegex(@"\d(?:[ \-]?\d){12,22}", RegexOptions.CultureInvariant, 1000)]
    private static partial Regex DigitRun();
    #endregion
}
