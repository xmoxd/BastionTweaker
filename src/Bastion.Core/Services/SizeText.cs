using System.Globalization;

namespace Bastion.Core.Services;

/// <summary>
/// Sizes for command-line output, in units of 1024 as Windows shows them: gigabytes from
/// 1 GB with two decimals, megabytes from 1 MB and kilobytes below, so a small size never
/// reads "0.00 GB". The app formats its own sizes from its resources.
/// </summary>
public static class SizeText
{
    #region Constants
    private const double BytesPerGigabyte = 1024d * 1024d * 1024d;
    private const double BytesPerMegabyte = 1024d * 1024d;
    private const double BytesPerKilobyte = 1024d;
    #endregion

    #region Static Methods
    public static string Format(long bytes)
    {
        return Format(bytes, "0.00");
    }

    /// <summary>
    /// As <see cref="Format(long)"/>, with at most one decimal for gigabytes ("12.4 GB"), as
    /// notifications show sizes.
    /// </summary>
    public static string FormatBrief(long bytes)
    {
        return Format(bytes, "0.#");
    }

    private static string Format(long bytes, string gigabyteFormat)
    {
        if (bytes >= BytesPerGigabyte)
            return (bytes / BytesPerGigabyte).ToString(gigabyteFormat, CultureInfo.InvariantCulture) + " GB";

        if (bytes >= BytesPerMegabyte)
            return (bytes / BytesPerMegabyte).ToString("0.#", CultureInfo.InvariantCulture) + " MB";

        long kilobytes = bytes <= 0 ? 0L : Math.Max(1L, (long)Math.Round(bytes / BytesPerKilobyte));
        return kilobytes.ToString(CultureInfo.InvariantCulture) + " KB";
    }
    #endregion
}
