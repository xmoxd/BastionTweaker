using Bastion.Core.Enums;
using Bastion.Core.Interfaces;
using Bastion.Core.Models;

namespace Bastion.App.SampleData;

/// <summary>
/// The fictional PC's graphics, as the Figma frames show them: an RTX 4070 with a driver
/// from 12 March 2026, a 165 Hz display running at 144 Hz and a 60 Hz one.
///
/// --sample-graphics= picks another frame: "none" for an Intel laptop with no Nvidia card,
/// "not-read" for settings Bastion could not read, "no-app" for the Nvidia app missing.
/// </summary>
public sealed class SampleGraphics : IGraphicsInventorySource
{
    #region Constants
    public const string Switch = "--sample-graphics=";
    private const string NoCard = "none";
    private const string NotRead = "not-read";
    private const string NoApp = "no-app";
    #endregion

    #region Fields
    private readonly string variant;
    #endregion

    public SampleGraphics()
    {
        string? argument = Environment.GetCommandLineArgs().FirstOrDefault(argument => argument.StartsWith(Switch, StringComparison.OrdinalIgnoreCase));
        variant = argument == null ? string.Empty : argument[Switch.Length..];
    }

    #region Public Methods
    public GraphicsInventory Read()
    {
        if (string.Equals(variant, NoCard, StringComparison.OrdinalIgnoreCase))
            return Laptop();

        bool read = !string.Equals(variant, NotRead, StringComparison.OrdinalIgnoreCase);
        return new GraphicsInventory
        {
            Cards = [new GraphicsCard { Name = "NVIDIA GeForce RTX 4070", Vendor = GpuVendor.Nvidia, DriverVersion = "566.14", DriverDate = new DateOnly(2026, 3, 12), SupportsFrameGeneration = true }],
            Displays =
            [
                new DisplayInfo { Name = "Contoso 27Q", IsPrimary = true, Width = 2560, Height = 1440, RefreshHz = 144, HighestRefreshHz = 165, VariableRefresh = VariableRefreshSupport.Supported, HdrSupported = true, HdrOn = false },
                new DisplayInfo { Name = "Fabrikam 24", Width = 1920, Height = 1080, RefreshHz = 60, HighestRefreshHz = 60, VariableRefresh = VariableRefreshSupport.NotSupported, HdrSupported = false }
            ],
            Windows = new WindowsGraphicsSettings { HardwareScheduling = false, VariableRefresh = true, WindowedOptimizations = true, GameMode = true },
            NvidiaState = read ? NvidiaSettingsState.Read : NvidiaSettingsState.NotRead,
            Nvidia = read ? new NvidiaGlobalSettings { VerticalSync = VerticalSyncMode.ApplicationSetting, LowLatency = LowLatencyMode.Off, PowerManagement = PowerManagementMode.PreferMaximumPerformance, MaxFrameRate = 0, GSync = true } : null,
            NvidiaAppInstalled = !string.Equals(variant, NoApp, StringComparison.OrdinalIgnoreCase)
        };
    }
    #endregion

    #region Static Methods
    private static GraphicsInventory Laptop()
    {
        return new GraphicsInventory
        {
            Cards = [new GraphicsCard { Name = "Intel Iris Xe Graphics", Vendor = GpuVendor.Intel, DriverVersion = "31.0.101.5590" }],
            Displays = [new DisplayInfo { Name = "Built-in display", IsPrimary = true, IsBuiltIn = true, Width = 1920, Height = 1200, RefreshHz = 60, HighestRefreshHz = 120, VariableRefresh = VariableRefreshSupport.Supported, HdrSupported = false }],
            Windows = new WindowsGraphicsSettings { HardwareScheduling = true, VariableRefresh = false, WindowedOptimizations = false, GameMode = false },
            NvidiaState = NvidiaSettingsState.NoCard
        };
    }
    #endregion
}
