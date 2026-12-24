using System.Globalization;

namespace Bastion.Windows.Graphics;

/// <summary>
/// Nvidia's driver version as the Nvidia app shows it, from the Windows driver version:
/// 32.0.15.6614 is 566.14 (the last five digits of the last two parts).
/// </summary>
public static class NvidiaDriverVersion
{
    #region Static Methods
    public static string? FromWindowsVersion(string? windowsVersion)
    {
        if (string.IsNullOrWhiteSpace(windowsVersion))
            return null;

        string[] parts = windowsVersion.Trim().Split('.');
        if (parts.Length != 4 || !parts.All(part => part.Length > 0 && part.All(char.IsAsciiDigit)))
            return null;

        string digits = parts[2] + parts[3].PadLeft(4, '0');
        if (digits.Length < 5)
            return null;

        string last = digits[^5..];
        int major = int.Parse(last[..3], CultureInfo.InvariantCulture);
        return major.ToString(CultureInfo.InvariantCulture) + "." + last[3..];
    }
    #endregion
}
