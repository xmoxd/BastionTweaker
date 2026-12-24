using System.Globalization;

namespace Bastion.Windows.Storage;

/// <summary>
/// Orders version folder names such as "10.0.302", "10.0.100-rc.2.25502.107" and
/// "10.0.26100.0". Numeric parts compare as numbers, a release sorts after its
/// prereleases, and prerelease labels compare part by part.
/// </summary>
internal sealed class KitVersionComparer : IComparer<string>
{
    #region Constants
    private const char PrereleaseSeparator = '-';
    private const char PartSeparator = '.';
    private const int MaxNumericParts = 4;
    #endregion

    #region Static Fields
    public static readonly KitVersionComparer Instance = new KitVersionComparer();
    #endregion

    #region Public Methods
    public int Compare(string? x, string? y)
    {
        if (x == null || y == null)
            return string.CompareOrdinal(x, y);

        SplitVersion(x, out int[] leftNumbers, out string leftLabel);
        SplitVersion(y, out int[] rightNumbers, out string rightLabel);

        for (int index = 0; index < MaxNumericParts; index++)
        {
            int left = index < leftNumbers.Length ? leftNumbers[index] : 0;
            int right = index < rightNumbers.Length ? rightNumbers[index] : 0;

            if (left != right)
                return left.CompareTo(right);
        }

        return CompareLabels(leftLabel, rightLabel);
    }
    #endregion

    #region Private Methods
    private static int CompareLabels(string left, string right)
    {
        if (left.Length == 0 || right.Length == 0)
            return right.Length.CompareTo(left.Length);

        string[] leftParts = left.Split(PartSeparator);
        string[] rightParts = right.Split(PartSeparator);

        for (int index = 0; index < Math.Min(leftParts.Length, rightParts.Length); index++)
        {
            bool leftIsNumber = int.TryParse(leftParts[index], NumberStyles.None, CultureInfo.InvariantCulture, out int leftNumber);
            bool rightIsNumber = int.TryParse(rightParts[index], NumberStyles.None, CultureInfo.InvariantCulture, out int rightNumber);
            int result = leftIsNumber && rightIsNumber ? leftNumber.CompareTo(rightNumber) : string.CompareOrdinal(leftParts[index], rightParts[index]);

            if (result != 0)
                return result;
        }

        return leftParts.Length.CompareTo(rightParts.Length);
    }

    private static void SplitVersion(string version, out int[] numbers, out string label)
    {
        int separatorIndex = version.IndexOf(PrereleaseSeparator, StringComparison.Ordinal);
        string numericPart = separatorIndex < 0 ? version : version.Substring(0, separatorIndex);
        label = separatorIndex < 0 ? string.Empty : version.Substring(separatorIndex + 1);
        numbers = numericPart.Split(PartSeparator).Select(part => int.Parse(part, NumberStyles.None, CultureInfo.InvariantCulture)).ToArray();
    }
    #endregion

    #region Static Methods
    /// <summary>
    /// True when the name is a version: one to four numbers separated by dots, optionally
    /// followed by a hyphen and a prerelease label.
    /// </summary>
    public static bool IsVersion(string name)
    {
        int separatorIndex = name.IndexOf(PrereleaseSeparator, StringComparison.Ordinal);
        string numericPart = separatorIndex < 0 ? name : name.Substring(0, separatorIndex);
        string[] parts = numericPart.Split(PartSeparator);

        if (parts.Length > MaxNumericParts)
            return false;

        return parts.All(part => part.Length > 0 && part.Length <= 9 && part.All(char.IsAsciiDigit));
    }
    #endregion
}
