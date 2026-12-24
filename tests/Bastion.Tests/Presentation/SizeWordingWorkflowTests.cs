using System.Globalization;
using Bastion.Core.Services;
using Bastion.Presentation.Services;
using Bastion.Tests.Fixtures;

namespace Bastion.Tests.Presentation;

/// <summary>
/// Sizes read in the unit that suits them everywhere they appear: below 1 GB in MB, below
/// 1 MB in KB, never "0.00 GB".
/// </summary>
public sealed class SizeWordingWorkflowTests : IDisposable
{
    #region Constants
    private const long Kilobyte = 1024L;
    private const long Megabyte = 1024L * 1024L;
    private const long Gigabyte = 1024L * 1024L * 1024L;
    #endregion

    #region Fields
    private readonly CultureInfo originalCulture = CultureInfo.CurrentCulture;
    #endregion

    public SizeWordingWorkflowTests()
    {
        CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo("en-US");
    }

    #region Public Methods
    [Fact]
    public void TheAppShowsGigabytesMegabytesAndKilobytesByTheirSize()
    {
        DisplayFormatter formatter = new DisplayFormatter(new ResourceFileStrings());

        Assert.Equal("640 MB", formatter.FormatItemSize(640 * Megabyte));
        Assert.Equal("640 MB", formatter.FormatTotalSize(640 * Megabyte));
        Assert.Equal("2.4 MB", formatter.FormatItemSize((long)(2.4 * Megabyte)));
        Assert.Equal("12 KB", formatter.FormatItemSize(12 * Kilobyte));
        Assert.Equal("1 KB", formatter.FormatItemSize(10));
        Assert.Equal("0 KB", formatter.FormatItemSize(0));
        Assert.Equal("1.50 GB", formatter.FormatItemSize(Gigabyte + Gigabyte / 2));
        Assert.Equal("1.5 GB", formatter.FormatTotalSize(Gigabyte + Gigabyte / 2));
        Assert.Equal("476 GB", formatter.FormatWholeSize(476 * Gigabyte));
        Assert.Equal("1,863 GB", formatter.FormatWholeSize(1863 * Gigabyte));
        Assert.Equal("312 MB", formatter.FormatCompactSize(312 * Megabyte));
        Assert.Equal("1,284", DisplayFormatter.FormatNumber(1284));
    }

    [Fact]
    public void TheCommandLineUsesTheSameUnits()
    {
        Assert.Equal("640 MB", SizeText.Format(640 * Megabyte));
        Assert.Equal("12 KB", SizeText.Format(12 * Kilobyte));
        Assert.Equal("3.50 GB", SizeText.Format(3 * Gigabyte + Gigabyte / 2));
        Assert.Equal("0 KB", SizeText.Format(0));
    }
    #endregion

    #region Interface Implementations
    void IDisposable.Dispose()
    {
        CultureInfo.CurrentCulture = originalCulture;
    }
    #endregion
}
