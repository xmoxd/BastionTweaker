using Bastion.Core.Enums;
using Bastion.Core.Models;
using Bastion.Tests.Fixtures;
using Bastion.Windows.Graphics;

namespace Bastion.Tests.Graphics;

/// <summary>
/// How the graphics facts are read: the Nvidia library is loaded only by its full path in
/// the Windows system folder after its Nvidia signature is verified; the driver's raw values,
/// version numbers, EDID and Windows' settings strings are read as designed.
/// </summary>
public sealed class GraphicsReadingTests : IDisposable
{
    #region Fields
    private readonly string systemFolder = Path.Join(Path.GetTempPath(), "bastion-system-" + Guid.NewGuid().ToString("N"));
    private readonly List<string> loaded = [];
    #endregion

    public GraphicsReadingTests()
    {
        Directory.CreateDirectory(systemFolder);
    }

    #region Public Methods
    [Fact]
    public void WithoutTheLibraryInTheSystemFolderNothingIsLoaded()
    {
        NvidiaDriverSettings settings = new NvidiaDriverSettings(systemFolder, path => NvidiaDriverSettings.NvidiaPublisher, Load);

        Assert.Null(settings.Read());
        Assert.Empty(loaded);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("Contoso Ltd")]
    [InlineData("NVIDIA Corporation Fake")]
    public void ALibraryNotSignedByNvidiaIsNeverLoaded(string? publisher)
    {
        File.WriteAllBytes(Path.Join(systemFolder, NvidiaDriverSettings.LibraryFileName), [0x4D, 0x5A]);
        NvidiaDriverSettings settings = new NvidiaDriverSettings(systemFolder, path => publisher, Load);

        Assert.Null(settings.FindTrustedLibrary());
        Assert.Null(settings.Read());
        Assert.Empty(loaded);
    }

    [Fact]
    public void ASignedLibraryIsLoadedByItsFullSystemFolderPathOnly()
    {
        string library = Path.Join(systemFolder, NvidiaDriverSettings.LibraryFileName);
        File.WriteAllBytes(library, [0x4D, 0x5A]);
        List<string> checkedPaths = [];
        NvidiaDriverSettings settings = new NvidiaDriverSettings(systemFolder, path =>
        {
            checkedPaths.Add(path);
            return NvidiaDriverSettings.NvidiaPublisher;
        }, Load);

        Assert.Null(settings.Read());

        Assert.Equal([library], checkedPaths);
        Assert.Equal([library], loaded);
        Assert.True(Path.IsPathFullyQualified(loaded[0]));
    }

    [Fact]
    public void ARelativeSystemFolderIsRefused()
    {
        NvidiaDriverSettings settings = new NvidiaDriverSettings("System32", path => NvidiaDriverSettings.NvidiaPublisher, Load);

        Assert.Null(settings.FindTrustedLibrary());
    }

    [Fact]
    public void TheSourceNeverLoadsTheNvidiaLibraryByName()
    {
        string root = ResourceFileStrings.FindRepositoryRoot();
        foreach (string file in Directory.EnumerateFiles(Path.Join(root, "src"), "*.cs", SearchOption.AllDirectories).Where(file => !file.Contains(@"\obj\", StringComparison.OrdinalIgnoreCase)))
        {
            string text = File.ReadAllText(file);
            Assert.DoesNotContain("DllImport(\"nvapi", text, StringComparison.OrdinalIgnoreCase);
            Assert.DoesNotContain("LibraryImport(\"nvapi", text, StringComparison.OrdinalIgnoreCase);
            Assert.DoesNotContain("Load(\"nvapi", text, StringComparison.OrdinalIgnoreCase);
            Assert.DoesNotContain("LoadLibrary(\"nvapi", text, StringComparison.OrdinalIgnoreCase);
        }
    }

    [Fact]
    public void TheDriversRawValuesBecomeSettingsAndMissingOnesAreTheDefaults()
    {
        NvidiaGlobalSettings defaults = NvidiaDriverSettings.Map(new Dictionary<uint, uint?>());
        Assert.Equal((VerticalSyncMode.ApplicationSetting, LowLatencyMode.Off, PowerManagementMode.Normal, 0, (bool?)null), (defaults.VerticalSync, defaults.LowLatency, defaults.PowerManagement, defaults.MaxFrameRate, defaults.GSync));

        NvidiaGlobalSettings set = NvidiaDriverSettings.Map(new Dictionary<uint, uint?>
        {
            [NvidiaDriverSettings.VerticalSyncSetting] = 0x47814940,
            [NvidiaDriverSettings.LowLatencyStateSetting] = 2,
            [NvidiaDriverSettings.PowerStateSetting] = 1,
            [NvidiaDriverSettings.FrameRateLimitSetting] = 162,
            [NvidiaDriverSettings.VariableRefreshModeSetting] = 1
        });
        Assert.Equal((VerticalSyncMode.On, LowLatencyMode.Ultra, PowerManagementMode.PreferMaximumPerformance, 162, (bool?)true), (set.VerticalSync, set.LowLatency, set.PowerManagement, set.MaxFrameRate, set.GSync));

        Assert.Equal(LowLatencyMode.On, NvidiaDriverSettings.Map(new Dictionary<uint, uint?> { [NvidiaDriverSettings.PreRenderLimitSetting] = 1 }).LowLatency);
    }

    [Theory]
    [InlineData("32.0.15.6614", "566.14")]
    [InlineData("31.0.15.5222", "552.22")]
    [InlineData("32.0.15.7602", "576.02")]
    [InlineData("not a version", null)]
    [InlineData(null, null)]
    public void NvidiasDriverVersionIsReadFromTheWindowsVersion(string? windows, string? expected)
    {
        Assert.Equal(expected, NvidiaDriverVersion.FromWindowsVersion(windows));
    }

    [Fact]
    public void AWideRangeLimitsDescriptorMeansVariableRefreshAndANarrowOneDoesNot()
    {
        (VariableRefreshSupport support, int? minimum, int? maximum) = EdidReader.ReadVariableRefresh(Edid(48, 165));
        Assert.Equal((VariableRefreshSupport.Supported, 48, 165), (support, minimum, maximum));

        Assert.Equal(VariableRefreshSupport.NotSupported, EdidReader.ReadVariableRefresh(Edid(56, 76)).Support);
        Assert.Equal(VariableRefreshSupport.Unknown, EdidReader.ReadVariableRefresh(null).Support);
        Assert.Equal(VariableRefreshSupport.Unknown, EdidReader.ReadVariableRefresh(new byte[128]).Support);
    }

    [Fact]
    public void AFreeSyncBlockGivesItsOwnRange()
    {
        byte[] edid = new byte[256];
        Array.Copy(Edid(56, 76), edid, 128);
        edid[126] = 1;
        int cta = 128;
        edid[cta] = 0x02;
        edid[cta + 1] = 3;
        edid[cta + 2] = 4 + 9;
        // Vendor-specific block, length 8: OUI 00-00-1A, then AMD's version bytes and 40-144 Hz.
        edid[cta + 4] = (3 << 5) | 8;
        edid[cta + 5] = 0x1A;
        edid[cta + 6] = 0x00;
        edid[cta + 7] = 0x00;
        edid[cta + 8] = 0x01;
        edid[cta + 9] = 0x01;
        edid[cta + 10] = 40;
        edid[cta + 11] = 144;

        Assert.Equal((VariableRefreshSupport.Supported, (int?)40, (int?)144), EdidReader.ReadVariableRefresh(edid));
    }

    [Theory]
    [InlineData("VRROptimizeEnable=1;SwapEffectUpgradeEnable=0;", "VRROptimizeEnable", true)]
    [InlineData("VRROptimizeEnable=1;SwapEffectUpgradeEnable=0;", "SwapEffectUpgradeEnable", false)]
    [InlineData("SwapEffectUpgradeEnable=1;", "VRROptimizeEnable", null)]
    [InlineData(null, "VRROptimizeEnable", null)]
    public void WindowsGraphicsFlagsAreReadFromTheUsersSettingsString(string? globals, string name, bool? expected)
    {
        Assert.Equal(expected, GraphicsInventoryReader.ReadFlag(globals, name));
    }

    [Theory]
    [InlineData(@"PCI\VEN_10DE&DEV_2786&SUBSYS_00000000", GpuVendor.Nvidia)]
    [InlineData(@"PCI\VEN_1002&DEV_744C", GpuVendor.Amd)]
    [InlineData(@"PCI\VEN_8086&DEV_7D55", GpuVendor.Intel)]
    [InlineData(@"VMBUS\{DA0A7802}", GpuVendor.Other)]
    public void TheVendorComesFromThePciId(string deviceId, GpuVendor expected)
    {
        Assert.Equal(expected, GraphicsInventoryReader.VendorOf(deviceId));
    }

    [Theory]
    [InlineData("NVIDIA GeForce RTX 4070", true)]
    [InlineData("NVIDIA GeForce RTX 5090", true)]
    [InlineData("NVIDIA GeForce RTX 3080", false)]
    [InlineData("NVIDIA GeForce GTX 1660", false)]
    public void OnlyRtx40And50CardsCountAsRunningFrameGeneration(string name, bool expected)
    {
        Assert.Equal(expected, GraphicsInventoryReader.SupportsFrameGeneration(name));
    }
    #endregion

    #region Private Methods
    private nint Load(string path)
    {
        loaded.Add(path);
        return 0;
    }
    #endregion

    #region Static Methods
    private static byte[] Edid(int minimum, int maximum)
    {
        byte[] edid = new byte[128];
        int descriptor = 72;
        edid[descriptor + 3] = 0xFD;
        edid[descriptor + 5] = (byte)minimum;
        edid[descriptor + 6] = (byte)maximum;
        return edid;
    }
    #endregion

    #region Interface Implementations
    public void Dispose()
    {
        if (Directory.Exists(systemFolder))
            Directory.Delete(systemFolder, true);
    }
    #endregion
}
