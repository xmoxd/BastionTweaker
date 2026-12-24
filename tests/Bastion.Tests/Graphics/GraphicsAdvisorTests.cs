using System.Text.Json;
using Bastion.Catalog;
using Bastion.Core.Enums;
using Bastion.Core.Models;
using Bastion.Core.Services;
using Bastion.Tests.Doubles;
using Json.Schema;

namespace Bastion.Tests.Graphics;

/// <summary>
/// The graphics recommendations against fake hardware: each comes from the catalog with its
/// condition, reason, source and confidence; settings that could not be read say so; and
/// without an Nvidia card only Windows-side recommendations appear.
/// </summary>
public sealed class GraphicsAdvisorTests
{
    #region Static Fields
    private static readonly JsonSchema schema = JsonSchema.FromText(CatalogResources.ReadResourceText(EmbeddedGraphicsCatalogSource.SchemaResourceName));
    #endregion

    #region Fields
    private readonly FixedTimeProvider clock = new FixedTimeProvider(new DateTimeOffset(2026, 12, 20, 12, 0, 0, TimeSpan.Zero));
    private readonly GraphicsAdvisor advisor;
    #endregion

    public GraphicsAdvisorTests()
    {
        advisor = new GraphicsAdvisor(new EmbeddedGraphicsCatalogSource(), clock);
    }

    #region Public Methods
    [Fact]
    public void TheGraphicsCatalogMatchesItsSchemaAndEveryRuleHasASource()
    {
        using JsonDocument document = JsonDocument.Parse(CatalogResources.ReadResourceText(EmbeddedGraphicsCatalogSource.ResourceName));

        Assert.True(schema.Evaluate(document.RootElement).IsValid);

        GraphicsCatalog catalog = new EmbeddedGraphicsCatalogSource().Load();
        Assert.Equal(Enum.GetValues<GraphicsCondition>().Length, catalog.Rules.Select(rule => rule.Condition).Distinct().Count());
        Assert.All(catalog.Rules, rule => Assert.NotEmpty(rule.Sources));
        Assert.All(catalog.Rules.Where(rule => rule.Action == GraphicsAction.WindowsSettings), rule => Assert.StartsWith("ms-settings:", rule.SettingsUri, StringComparison.Ordinal));
    }

    [Fact]
    public void TheSchemaRefusesARuleWithoutASourceOrWithAnUnknownCondition()
    {
        using JsonDocument document = JsonDocument.Parse("""
            { "schemaVersion": 1, "rules": [ { "id": "nvidia.folklore", "condition": "disableFullscreenOptimizations", "requiresNvidia": true, "title": "t", "now": "n", "suggested": "s", "reason": "r", "confidence": "high", "action": "nvidiaApp", "sources": [] } ] }
            """);

        Assert.False(schema.Evaluate(document.RootElement).IsValid);
    }

    [Fact]
    public void ANvidiaPcLikeTheDesignGetsEachRecommendationWithItsValues()
    {
        IReadOnlyList<GraphicsAdvice> advice = advisor.Advise(NvidiaPc());

        GraphicsAdvice refresh = Single(advice, "graphics.refresh-rate");
        Assert.Equal(AdviceConfidence.High, refresh.Confidence);
        Assert.Equal("Contoso 27Q", refresh.Values["display"]);
        Assert.Equal("144", refresh.Values["refresh"]);
        Assert.Equal("165", refresh.Values["highest"]);
        Assert.Equal("The display supports 165 Hz. A higher refresh rate reduces motion blur and screen tearing.", refresh.Reason);

        Assert.Equal("ApplicationSetting", Single(advice, "nvidia.gsync-vsync").Values["vsync"]);
        Assert.Equal("0", Single(advice, "nvidia.frame-limit").Values["limit"]);
        Assert.Equal("Off", Single(advice, "nvidia.low-latency").Values["lowLatency"]);
        Assert.Equal("PreferMaximumPerformance", Single(advice, "nvidia.power-management").Values["power"]);

        GraphicsAdvice scheduling = Single(advice, "windows.hardware-scheduling");
        Assert.Equal(AdviceConfidence.High, scheduling.Confidence);
        Assert.StartsWith("DLSS Frame Generation", scheduling.Reason, StringComparison.Ordinal);

        GraphicsAdvice driver = Single(advice, "nvidia.driver-age");
        Assert.Equal(AdviceConfidence.Low, driver.Confidence);
        Assert.Equal("283", driver.Values["days"]);

        Assert.All(advice, item => Assert.False(item.NowNotRead));
        Assert.DoesNotContain(advice, item => item.Rule.Id == "windows.game-mode");
    }

    [Fact]
    public void SettingsAlreadyAsSuggestedGiveNoRecommendation()
    {
        GraphicsInventory tuned = NvidiaPc(settings: new NvidiaGlobalSettings { VerticalSync = VerticalSyncMode.On, LowLatency = LowLatencyMode.On, PowerManagement = PowerManagementMode.Normal, MaxFrameRate = 162, GSync = true }, driverDate: new DateOnly(2026, 11, 30), scheduling: true, refresh: 165);

        IReadOnlyList<GraphicsAdvice> advice = advisor.Advise(tuned);

        Assert.Empty(advice);
    }

    [Fact]
    public void WhenTheDriverSettingsCouldNotBeReadThoseRecommendationsSayNotRead()
    {
        GraphicsInventory inventory = NvidiaPc(state: NvidiaSettingsState.NotRead);

        IReadOnlyList<GraphicsAdvice> advice = advisor.Advise(inventory);

        foreach (string id in new[] { "nvidia.gsync-vsync", "nvidia.frame-limit", "nvidia.low-latency", "nvidia.power-management" })
            Assert.True(Single(advice, id).NowNotRead, id);
        Assert.False(Single(advice, "graphics.refresh-rate").NowNotRead);
        Assert.Equal("165", Single(advice, "nvidia.frame-limit").Values["highest"]);
    }

    [Fact]
    public void WithoutAnNvidiaCardOnlyWindowsRecommendationsAppear()
    {
        GraphicsInventory laptop = new GraphicsInventory
        {
            Cards = [new GraphicsCard { Name = "Intel(R) Arc(TM) Graphics", Vendor = GpuVendor.Intel, DriverDate = new DateOnly(2024, 1, 1) }],
            Displays = [new DisplayInfo { Name = "Built-in display", IsPrimary = true, IsBuiltIn = true, Width = 1920, Height = 1200, RefreshHz = 60, HighestRefreshHz = 120, VariableRefresh = VariableRefreshSupport.Supported }],
            Windows = new WindowsGraphicsSettings { HardwareScheduling = null, VariableRefresh = false, WindowedOptimizations = false, GameMode = false },
            NvidiaState = NvidiaSettingsState.NoCard
        };

        IReadOnlyList<GraphicsAdvice> advice = advisor.Advise(laptop);

        Assert.Equal(["graphics.refresh-rate", "windows.windowed-optimizations", "windows.variable-refresh", "windows.game-mode"], advice.Select(item => item.Rule.Id));
        Assert.EndsWith("On battery, Windows may lower it again to save power.", Single(advice, "graphics.refresh-rate").Reason, StringComparison.Ordinal);
        Assert.All(advice, item => Assert.Equal(GraphicsAction.WindowsSettings, item.Rule.Action));
    }

    [Fact]
    public void HardwareSchedulingOnACardWithoutFrameGenerationIsMediumConfidence()
    {
        GraphicsInventory inventory = NvidiaPc(card: "NVIDIA GeForce RTX 3060");

        GraphicsAdvice scheduling = Single(advisor.Advise(inventory), "windows.hardware-scheduling");

        Assert.Equal(AdviceConfidence.Medium, scheduling.Confidence);
        Assert.DoesNotContain("Frame Generation", scheduling.Reason, StringComparison.Ordinal);
    }

    [Fact]
    public void FillingReplacesOnlyKnownPlaceholders()
    {
        Assert.Equal("A at 60 Hz {other}", GraphicsAdvisor.Fill("{display} at {refresh} Hz {other}", new Dictionary<string, string> { ["display"] = "A", ["refresh"] = "60" }));
    }
    #endregion

    #region Static Methods
    private static GraphicsAdvice Single(IReadOnlyList<GraphicsAdvice> advice, string id)
    {
        return Assert.Single(advice, item => string.Equals(item.Rule.Id, id, StringComparison.Ordinal));
    }

    private static GraphicsInventory NvidiaPc(NvidiaSettingsState state = NvidiaSettingsState.Read, NvidiaGlobalSettings? settings = null, DateOnly? driverDate = null, bool scheduling = false, int refresh = 144, string card = "NVIDIA GeForce RTX 4070")
    {
        return new GraphicsInventory
        {
            Cards = [new GraphicsCard { Name = card, Vendor = GpuVendor.Nvidia, DriverVersion = "566.14", DriverDate = driverDate ?? new DateOnly(2026, 3, 12), SupportsFrameGeneration = card.Contains("RTX 40", StringComparison.Ordinal) }],
            Displays =
            [
                new DisplayInfo { Name = "Contoso 27Q", IsPrimary = true, Width = 2560, Height = 1440, RefreshHz = refresh, HighestRefreshHz = 165, VariableRefresh = VariableRefreshSupport.Supported, VariableRefreshMinimumHz = 48, VariableRefreshMaximumHz = 165, HdrSupported = true, HdrOn = false },
                new DisplayInfo { Name = "Fabrikam 24", Width = 1920, Height = 1080, RefreshHz = 60, HighestRefreshHz = 60, VariableRefresh = VariableRefreshSupport.NotSupported, HdrSupported = false, HdrOn = false }
            ],
            Windows = new WindowsGraphicsSettings { HardwareScheduling = scheduling, VariableRefresh = true, WindowedOptimizations = true, GameMode = true },
            NvidiaState = state,
            Nvidia = state == NvidiaSettingsState.Read ? settings ?? new NvidiaGlobalSettings { VerticalSync = VerticalSyncMode.ApplicationSetting, LowLatency = LowLatencyMode.Off, PowerManagement = PowerManagementMode.PreferMaximumPerformance, MaxFrameRate = 0, GSync = true } : null,
            NvidiaAppInstalled = true
        };
    }
    #endregion
}
