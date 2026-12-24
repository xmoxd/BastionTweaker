using System.Globalization;
using Bastion.Catalog;
using Bastion.Core.Enums;
using Bastion.Core.Interfaces;
using Bastion.Core.Models;
using Bastion.Core.Services;
using Bastion.Presentation.Models;
using Bastion.Presentation.ViewModels;
using Bastion.Tests.Doubles;
using Bastion.Tests.Fixtures;

namespace Bastion.Tests.Presentation;

/// <summary>
/// The Graphics tab against fake hardware: the card, driver and global settings, each
/// display, the catalog's recommendations in the person's words, and the buttons that only
/// open the Nvidia app or a Windows settings page.
/// </summary>
public sealed class GraphicsViewModelTests : IDisposable
{
    #region Fields
    private readonly CultureInfo originalCulture = CultureInfo.CurrentCulture;
    private readonly FixedTimeProvider clock = new FixedTimeProvider(new DateTimeOffset(2026, 12, 20, 12, 0, 0, TimeSpan.Zero));
    private readonly RecordingShellLauncher shell = new RecordingShellLauncher();
    private readonly FixedInventory source = new FixedInventory();
    #endregion

    public GraphicsViewModelTests()
    {
        CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo("en-US");
    }

    #region Public Methods
    [Fact]
    public async Task TheCardDriverSettingsAndDisplaysAreDescribed()
    {
        source.Inventory = Desktop(NvidiaSettingsState.Read, true);

        GraphicsViewModel graphics = await LoadAsync();

        Assert.True(graphics.HasNvidia);
        Assert.False(graphics.HasNoNvidia);
        Assert.Equal("NVIDIA GeForce RTX 4070", graphics.CardName);
        Assert.Equal("Driver 566.14, released on 12 March 2026, 9 months ago", graphics.DriverText);
        Assert.Equal("Use the 3D application setting", graphics.VerticalSyncText);
        Assert.Equal("Off", graphics.LowLatencyText);
        Assert.Equal("Prefer maximum performance", graphics.PowerText);
        Assert.Equal("Off", graphics.FrameRateText);
        Assert.Equal("Global settings, read from the driver without changing them.", graphics.SettingsNote);
        Assert.Equal(
            [
                new DisplayLine("Contoso 27Q", "Main display, 2560 × 1440", "144 Hz of 165 Hz", "G-SYNC Compatible, on", "Supported, off"),
                new DisplayLine("Fabrikam 24", "1920 × 1080", "60 Hz of 60 Hz", "Not supported", "Not supported")
            ],
            graphics.Displays);
    }

    [Fact]
    public async Task EachRecommendationSaysWhatItIsNowInPlainWords()
    {
        source.Inventory = Desktop(NvidiaSettingsState.Read, true);

        GraphicsViewModel graphics = await LoadAsync();

        Assert.Equal(["graphics.refresh-rate", "nvidia.gsync-vsync", "nvidia.frame-limit", "nvidia.low-latency", "nvidia.power-management", "windows.hardware-scheduling", "nvidia.driver-age"], graphics.Recommendations.Select(row => row.Id));
        Assert.Equal("Contoso 27Q at 144 Hz", Row(graphics, "graphics.refresh-rate").NowText);
        Assert.Equal("165 Hz", Row(graphics, "graphics.refresh-rate").SuggestedText);
        Assert.Equal("High confidence", Row(graphics, "graphics.refresh-rate").ConfidenceText);
        Assert.Equal("G-SYNC on, vertical sync left to each game", Row(graphics, "nvidia.gsync-vsync").NowText);
        Assert.Equal("No limit", Row(graphics, "nvidia.frame-limit").NowText);
        Assert.Equal("A limit just under 165 FPS, applied by Reflex or low latency mode", Row(graphics, "nvidia.frame-limit").SuggestedText);
        Assert.Equal("Low confidence", Row(graphics, "nvidia.frame-limit").ConfidenceText);
        Assert.Equal("Off", Row(graphics, "nvidia.low-latency").NowText);
        Assert.Equal("Prefer maximum performance, for all programs", Row(graphics, "nvidia.power-management").NowText);
        Assert.Equal("Released 9 months ago", Row(graphics, "nvidia.driver-age").NowText);
        Assert.Equal("Source: Nvidia, \"How To Reduce Lag\"; \"Manage 3D Settings (reference)\"", Row(graphics, "nvidia.frame-limit").SourceText);
        Assert.Equal("Source: Microsoft, \"Hardware Accelerated GPU Scheduling\"; Nvidia, \"Streamline SDK\"", Row(graphics, "windows.hardware-scheduling").SourceText);
        Assert.Equal("From Nvidia's and Microsoft's own guidance. The confidence label says how plainly they recommend it for a PC like this one.", graphics.RecommendationsIntro);
        Assert.False(graphics.HasNoRecommendations);
    }

    [Fact]
    public async Task TheButtonsOnlyOpenTheNvidiaAppOrAWindowsSettingsPage()
    {
        source.Inventory = Desktop(NvidiaSettingsState.Read, true);
        GraphicsViewModel graphics = await LoadAsync();

        RecommendationRowViewModel refresh = Row(graphics, "graphics.refresh-rate");
        Assert.Equal("Open Windows settings", refresh.ActionText);
        refresh.OpenCommand!.Execute(null);
        Assert.Equal(["ms-settings:display-advanced"], shell.AppLinks);

        RecommendationRowViewModel latency = Row(graphics, "nvidia.low-latency");
        Assert.Equal("Open Nvidia app", latency.ActionText);
        latency.OpenCommand!.Execute(null);
        Assert.Equal(1, shell.NvidiaAppOpened);
        Assert.Empty(shell.WebPages);
    }

    [Fact]
    public async Task WithoutTheNvidiaAppItsButtonsAreHiddenAndThePageSaysWhy()
    {
        source.Inventory = Desktop(NvidiaSettingsState.Read, false);

        GraphicsViewModel graphics = await LoadAsync();

        Assert.All(graphics.Recommendations.Where(row => row.Id.StartsWith("nvidia.", StringComparison.Ordinal)), row => Assert.False(row.HasAction));
        Assert.True(Row(graphics, "windows.hardware-scheduling").HasAction);
        Assert.EndsWith("The Nvidia app isn't installed, so the driver recommendations below have no button; change them in the app once it's installed.", graphics.SettingsNote, StringComparison.Ordinal);
    }

    [Fact]
    public async Task SettingsThatCouldNotBeReadAreSaidToBeNotRead()
    {
        source.Inventory = Desktop(NvidiaSettingsState.NotRead, true);

        GraphicsViewModel graphics = await LoadAsync();

        Assert.Equal("Not read", graphics.VerticalSyncText);
        Assert.Equal("Not read", graphics.FrameRateText);
        Assert.StartsWith("Global settings were not read.", graphics.SettingsNote, StringComparison.Ordinal);
        Assert.Equal("Not read", Row(graphics, "nvidia.low-latency").NowText);
        Assert.Equal("Supported", graphics.Displays[0].VariableRefreshText);
    }

    [Fact]
    public async Task WithoutAnNvidiaCardOnlyTheWindowsRecommendationsAreShown()
    {
        source.Inventory = new GraphicsInventory
        {
            Cards = [new GraphicsCard { Name = "Intel Iris Xe Graphics", Vendor = GpuVendor.Intel }],
            Displays = [new DisplayInfo { Name = "Built-in display", IsPrimary = true, IsBuiltIn = true, Width = 1920, Height = 1200, RefreshHz = 60, HighestRefreshHz = 120, VariableRefresh = VariableRefreshSupport.Supported, HdrSupported = false }],
            Windows = new WindowsGraphicsSettings { HardwareScheduling = true, VariableRefresh = false, WindowedOptimizations = false, GameMode = false },
            NvidiaState = NvidiaSettingsState.NoCard
        };

        GraphicsViewModel graphics = await LoadAsync();

        Assert.False(graphics.HasNvidia);
        Assert.True(graphics.HasNoNvidia);
        Assert.Equal("This PC uses Intel Iris Xe Graphics. Bastion shows the Windows settings only; driver settings are in the app from the graphics card's maker.", graphics.NoNvidiaMessage);
        Assert.Equal(["graphics.refresh-rate", "windows.windowed-optimizations", "windows.variable-refresh", "windows.game-mode"], graphics.Recommendations.Select(row => row.Id));
        Assert.EndsWith("On battery, Windows may lower it again to save power.", Row(graphics, "graphics.refresh-rate").Reason, StringComparison.Ordinal);
        Assert.Equal("Supported", graphics.Displays[0].VariableRefreshText);
        Assert.StartsWith("From Microsoft's own guidance.", graphics.RecommendationsIntro, StringComparison.Ordinal);
    }

    [Fact]
    public async Task NothingToRecommendIsSaid()
    {
        source.Inventory = new GraphicsInventory
        {
            Displays = [new DisplayInfo { Name = "Display", IsPrimary = true, Width = 1920, Height = 1080, RefreshHz = 60, HighestRefreshHz = 60 }],
            Windows = new WindowsGraphicsSettings { HardwareScheduling = true, VariableRefresh = true, WindowedOptimizations = true, GameMode = true },
            NvidiaState = NvidiaSettingsState.NoCard
        };

        GraphicsViewModel graphics = await LoadAsync();

        Assert.True(graphics.HasNoRecommendations);
        Assert.Equal("Bastion shows the Windows settings only; driver settings are in the app from the graphics card's maker.", graphics.NoNvidiaMessage);
    }

    [Theory]
    [InlineData(0, "less than a day")]
    [InlineData(1, "1 day")]
    [InlineData(45, "45 days")]
    [InlineData(400, "13 months")]
    [InlineData(800, "2 years")]
    public async Task TheDriversAgeIsSaidTheWayPeopleSayIt(int days, string age)
    {
        GraphicsInventory inventory = Desktop(NvidiaSettingsState.Read, true);
        GraphicsCard card = inventory.Cards[0];
        DateOnly today = DateOnly.FromDateTime(clock.GetLocalNow().DateTime);
        inventory.Cards[0] = new GraphicsCard { Name = card.Name, Vendor = card.Vendor, DriverVersion = card.DriverVersion, DriverDate = today.AddDays(-days) };
        source.Inventory = inventory;

        GraphicsViewModel graphics = await LoadAsync();

        Assert.EndsWith(", " + age + " ago", graphics.DriverText, StringComparison.Ordinal);
    }

    public void Dispose()
    {
        CultureInfo.CurrentCulture = originalCulture;
    }
    #endregion

    #region Private Methods
    private async Task<GraphicsViewModel> LoadAsync()
    {
        GraphicsViewModel graphics = new GraphicsViewModel(source, new GraphicsAdvisor(new EmbeddedGraphicsCatalogSource(), clock), shell, new ResourceFileStrings(), clock);
        await graphics.LoadAsync();
        Assert.True(graphics.IsShown);
        return graphics;
    }
    #endregion

    #region Static Methods
    private static RecommendationRowViewModel Row(GraphicsViewModel graphics, string id)
    {
        return Assert.Single(graphics.Recommendations, row => row.Id == id);
    }

    /// <summary>
    /// The Figma frame's desktop: an RTX 4070, a 165 Hz display at 144 Hz and a 60 Hz one,
    /// hardware scheduling off.
    /// </summary>
    private static GraphicsInventory Desktop(NvidiaSettingsState state, bool nvidiaApp)
    {
        return new GraphicsInventory
        {
            Cards = [new GraphicsCard { Name = "NVIDIA GeForce RTX 4070", Vendor = GpuVendor.Nvidia, DriverVersion = "566.14", DriverDate = new DateOnly(2026, 3, 12), SupportsFrameGeneration = true }],
            Displays =
            [
                new DisplayInfo { Name = "Fabrikam 24", Width = 1920, Height = 1080, RefreshHz = 60, HighestRefreshHz = 60, VariableRefresh = VariableRefreshSupport.NotSupported, HdrSupported = false },
                new DisplayInfo { Name = "Contoso 27Q", IsPrimary = true, Width = 2560, Height = 1440, RefreshHz = 144, HighestRefreshHz = 165, VariableRefresh = VariableRefreshSupport.Supported, HdrSupported = true, HdrOn = false }
            ],
            Windows = new WindowsGraphicsSettings { HardwareScheduling = false, VariableRefresh = true, WindowedOptimizations = true, GameMode = true },
            NvidiaState = state,
            Nvidia = state == NvidiaSettingsState.Read ? new NvidiaGlobalSettings { VerticalSync = VerticalSyncMode.ApplicationSetting, LowLatency = LowLatencyMode.Off, PowerManagement = PowerManagementMode.PreferMaximumPerformance, GSync = true } : null,
            NvidiaAppInstalled = nvidiaApp
        };
    }
    #endregion

    private sealed class FixedInventory : IGraphicsInventorySource
    {
        public GraphicsInventory Inventory { get; set; } = new GraphicsInventory();

        public GraphicsInventory Read()
        {
            return Inventory;
        }
    }
}
