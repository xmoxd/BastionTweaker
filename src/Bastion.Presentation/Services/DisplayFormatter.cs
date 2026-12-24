using System.Globalization;
using Bastion.Presentation.Constants;
using Bastion.Presentation.Interfaces;

namespace Bastion.Presentation.Services;

/// <summary>
/// Turns sizes, dates and resource formats into the text the pages show. Sizes use units of
/// 1024 as Windows shows them: gigabytes from 1 GB, megabytes from 1 MB and kilobytes below,
/// so a small size never reads "0.00 GB". Gigabytes have no decimals for drives, one for
/// totals and two for single items, with thousands separators (1,188 GB); megabytes have
/// one decimal below 10 MB.
/// </summary>
public sealed class DisplayFormatter
{
    #region Constants
    public const string OneSuffix = "_One";
    private const double BytesPerGigabyte = 1024d * 1024d * 1024d;
    private const double BytesPerMegabyte = 1024d * 1024d;
    private const double BytesPerKilobyte = 1024d;
    private const double SmallMegabytes = 10d;
    private const string SmallMegabyteFormat = "0.#";
    private const string WholeFormat = "#,0";
    private const string TotalFormat = "#,0.0";
    private const string ItemFormat = "#,0.00";
    #endregion

    #region Fields
    private readonly ILocalizedStrings strings;
    #endregion

    public DisplayFormatter(ILocalizedStrings strings)
    {
        this.strings = strings;
    }

    #region Public Methods
    public string GetString(string key)
    {
        return strings.GetString(key);
    }

    /// <summary>
    /// Fills the resource format stored under the key with the values.
    /// </summary>
    public string Format(string key, params object[] values)
    {
        return string.Format(CultureInfo.CurrentCulture, strings.GetString(key), values);
    }

    /// <summary>
    /// A count with the singular wording for one and the plural for any other number,
    /// such as "1 change" and "3 changes".
    /// </summary>
    public string FormatCount(int count, string oneKey, string otherKey)
    {
        return count == 1 ? GetString(oneKey) : Format(otherKey, count.ToString("N0", CultureInfo.CurrentCulture));
    }

    /// <summary>
    /// Formats with the one key when the count is 1, otherwise with the other key. The
    /// values fill the text as usual; the count is not added to them.
    /// </summary>
    public string FormatPlural(long count, string oneKey, string otherKey, params object[] values)
    {
        return Format(count == 1 ? oneKey : otherKey, values);
    }

    /// <summary>
    /// A duration in whole minutes, with hours from one hour: "25 min", "1 h 5 min". Anything
    /// under a minute reads as "under a minute".
    /// </summary>
    public string FormatDuration(TimeSpan duration)
    {
        int minutes = (int)Math.Floor(duration.TotalMinutes);
        if (minutes < 1)
            return GetString(StringKeys.DurationUnderMinute);
        if (minutes < 60)
            return Format(StringKeys.DurationMinutes, minutes.ToString(CultureInfo.CurrentCulture));
        return Format(StringKeys.DurationHoursMinutes, (minutes / 60).ToString("N0", CultureInfo.CurrentCulture), (minutes % 60).ToString(CultureInfo.CurrentCulture));
    }

    public string FormatWholeSize(long bytes)
    {
        return FormatSize(bytes, WholeFormat);
    }

    public string FormatTotalSize(long bytes)
    {
        return FormatSize(bytes, TotalFormat);
    }

    public string FormatItemSize(long bytes)
    {
        return FormatSize(bytes, ItemFormat);
    }

    /// <summary>
    /// A gigabyte or more with one decimal, as 1.4 GB; less as megabytes or kilobytes.
    /// </summary>
    public string FormatCompactSize(long bytes)
    {
        return FormatTotalSize(bytes);
    }

    /// <summary>
    /// A count with thousands separators, as 1,284.
    /// </summary>
    public static string FormatNumber(long count)
    {
        return count.ToString("N0", CultureInfo.CurrentCulture);
    }

    /// <summary>
    /// A drive as Explorer names it, such as "Projects (D:)", or "Local Disk (C:)" when it has
    /// no label.
    /// </summary>
    public string FormatDriveName(string rootPath, string label)
    {
        string name = string.IsNullOrWhiteSpace(label) ? GetString(StringKeys.HomeDriveLocalDisk) : label;
        return Format(StringKeys.HomeDriveName, name, rootPath.TrimEnd('\\'));
    }

    /// <summary>
    /// The time of day in the person's own format, such as 14:02.
    /// </summary>
    public static string FormatTime(DateTimeOffset time)
    {
        return time.ToLocalTime().ToString("t", CultureInfo.CurrentCulture);
    }

    public string FormatShortDate(DateTimeOffset time)
    {
        return time.ToLocalTime().ToString(strings.GetString(StringKeys.FormatShortDate), CultureInfo.CurrentCulture);
    }

    public string FormatLongDate(DateTimeOffset time)
    {
        return time.ToLocalTime().ToString(strings.GetString(StringKeys.FormatLongDate), CultureInfo.CurrentCulture);
    }

    public string FormatLongDate(DateOnly date)
    {
        return date.ToString(strings.GetString(StringKeys.FormatLongDate), CultureInfo.CurrentCulture);
    }
    #endregion

    #region Private Methods
    private string FormatSize(long bytes, string gigabyteFormat)
    {
        // Nothing at all reads as "0 GB" in totals; a single empty item as "0 KB".
        if (bytes <= 0 && !string.Equals(gigabyteFormat, ItemFormat, StringComparison.Ordinal))
            return Format(StringKeys.SizeGigabytes, 0.ToString(CultureInfo.CurrentCulture));

        if (bytes >= BytesPerGigabyte)
            return Format(StringKeys.SizeGigabytes, (bytes / BytesPerGigabyte).ToString(gigabyteFormat, CultureInfo.CurrentCulture));

        if (bytes >= BytesPerMegabyte)
        {
            double megabytes = bytes / BytesPerMegabyte;
            string format = megabytes < SmallMegabytes ? SmallMegabyteFormat : WholeFormat;
            return Format(StringKeys.SizeMegabytes, megabytes.ToString(format, CultureInfo.CurrentCulture));
        }

        long kilobytes = bytes <= 0 ? 0L : Math.Max(1L, (long)Math.Round(bytes / BytesPerKilobyte));
        return Format(StringKeys.SizeKilobytes, kilobytes.ToString("N0", CultureInfo.CurrentCulture));
    }
    #endregion
}
