using System.Globalization;
using Bastion.Core.Interfaces;
using Bastion.Core.Models;

namespace Bastion.Core.Services;

/// <summary>
/// The measurements tweaks fill in: the system drive, and a fixed page file size of one and
/// a half times the most the page files have been used since Windows started, rounded up to
/// a whole gigabyte and never below 4 GB.
/// </summary>
public sealed class SystemTweakMeasurements : ITweakMeasurements
{
    #region Constants
    public const string SystemDrive = "systemDrive";
    public const string PageFileMegabytes = "pageFileMegabytes";

    /// <summary>
    /// The measurement names a tweak's "measurement" can hold, shown in its explanation.
    /// </summary>
    public const string PageFileMeasurement = "pageFile";
    public const string HibernationFileMeasurement = "hibernationFile";
    private const long Megabyte = 1024L * 1024;
    private const long Gigabyte = 1024L * Megabyte;
    private const long SmallestFixedPageFile = 4 * Gigabyte;
    #endregion

    #region Fields
    private readonly ISystemFileSettings systemFiles;
    #endregion

    public SystemTweakMeasurements(ISystemFileSettings systemFiles)
    {
        this.systemFiles = systemFiles;
    }

    #region Public Methods
    public string? Resolve(string name)
    {
        if (string.Equals(name, SystemDrive, StringComparison.Ordinal))
            return Path.GetPathRoot(Environment.SystemDirectory)?.TrimEnd('\\');

        if (string.Equals(name, PageFileMegabytes, StringComparison.Ordinal))
        {
            PageFileMeasurement? measurement = MeasurePageFile();
            return measurement == null ? null : (measurement.FixedBytes / Megabyte).ToString(CultureInfo.InvariantCulture);
        }

        return null;
    }

    public PageFileMeasurement? MeasurePageFile()
    {
        IReadOnlyList<PageFileUsage> pageFiles = systemFiles.GetPageFiles();

        if (pageFiles.Count == 0)
            return null;

        long peak = pageFiles.Sum(pageFile => pageFile.PeakUsage);
        return new PageFileMeasurement(peak, FixedSizeFor(peak));
    }

    public long? MeasureHibernationSaving()
    {
        long size = systemFiles.GetHibernationSettings().FileSize;
        return size > 0 ? size / 2 : null;
    }
    #endregion

    #region Static Methods
    public static long FixedSizeFor(long peakBytes)
    {
        long wanted = peakBytes + (peakBytes / 2);
        long rounded = (wanted + Gigabyte - 1) / Gigabyte * Gigabyte;
        return Math.Max(SmallestFixedPageFile, rounded);
    }
    #endregion
}
