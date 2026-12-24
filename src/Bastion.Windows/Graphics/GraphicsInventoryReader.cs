using System.Globalization;
using System.Management;
using System.Runtime.InteropServices;
using System.Text.RegularExpressions;
using Bastion.Core.Enums;
using Bastion.Core.Interfaces;
using Bastion.Core.Models;
using Bastion.Windows.Signing;
using Microsoft.Win32;

namespace Bastion.Windows.Graphics;

/// <summary>
/// Reads the graphics cards (from Windows' video controller list), the displays, Windows'
/// own graphics settings (from the signed-in user's registry and the graphics driver key)
/// and, with an Nvidia card, the driver's global settings. Changes nothing.
/// </summary>
public sealed partial class GraphicsInventoryReader : IGraphicsInventorySource
{
    #region Constants
    private const string VideoControllerQuery = "SELECT Name, DriverVersion, DriverDate, PNPDeviceID FROM Win32_VideoController";
    private const string GraphicsDriversKey = @"SYSTEM\CurrentControlSet\Control\GraphicsDrivers";
    private const string HardwareSchedulingValue = "HwSchMode";
    private const string UserGpuPreferencesKey = @"Software\Microsoft\DirectX\UserGpuPreferences";
    private const string GlobalSettingsValue = "DirectXUserGlobalSettings";
    private const string GameBarKey = @"Software\Microsoft\GameBar";
    private const string GameModeValue = "AutoGameModeEnabled";
    private const int HardwareSchedulingOn = 2;
    private const int HardwareSchedulingOff = 1;
    #endregion

    #region Fields
    private readonly IDesktopUser desktopUser;
    private readonly NvidiaDriverSettings nvidiaSettings;
    #endregion

    public GraphicsInventoryReader(IDesktopUser desktopUser)
    {
        this.desktopUser = desktopUser;
        nvidiaSettings = NvidiaDriverSettings.CreateDefault(AuthenticodeSigner.GetVerifiedPublisher);
    }

    #region Public Methods
    public GraphicsInventory Read()
    {
        List<GraphicsCard> cards = ReadCards();
        bool nvidia = cards.Any(card => card.Vendor == GpuVendor.Nvidia);
        NvidiaGlobalSettings? settings = nvidia ? nvidiaSettings.Read() : null;

        return new GraphicsInventory
        {
            Cards = cards,
            Displays = ReadDisplays(),
            Windows = ReadWindowsSettings(),
            NvidiaState = !nvidia ? NvidiaSettingsState.NoCard : settings == null ? NvidiaSettingsState.NotRead : NvidiaSettingsState.Read,
            Nvidia = settings,
            NvidiaAppInstalled = nvidia && NvidiaApp.Find() != null
        };
    }
    #endregion

    #region Private Methods
    private WindowsGraphicsSettings ReadWindowsSettings()
    {
        string? globals = ReadUserValue(UserGpuPreferencesKey, GlobalSettingsValue) as string;
        object? gameMode = ReadUserValue(GameBarKey, GameModeValue);
        object? scheduling = ReadMachineValue(GraphicsDriversKey, HardwareSchedulingValue);

        return new WindowsGraphicsSettings
        {
            HardwareScheduling = scheduling is int mode ? (mode == HardwareSchedulingOn ? true : mode == HardwareSchedulingOff ? false : null) : null,
            VariableRefresh = ReadFlag(globals, "VRROptimizeEnable"),
            WindowedOptimizations = ReadFlag(globals, "SwapEffectUpgradeEnable"),
            // Game Mode is on unless it was turned off.
            GameMode = gameMode is int on ? on != 0 : true
        };
    }

    private object? ReadUserValue(string keyPath, string valueName)
    {
        try
        {
            string? sid = desktopUser.Find()?.Sid;
            using RegistryKey? key = sid == null ? Registry.CurrentUser.OpenSubKey(keyPath) : Registry.Users.OpenSubKey(sid + "\\" + keyPath);
            return key?.GetValue(valueName);
        }
        catch (Exception exception) when (exception is UnauthorizedAccessException or System.Security.SecurityException or IOException)
        {
            return null;
        }
    }
    #endregion

    #region Static Methods
    /// <summary>
    /// Reads one "Name=1;" entry of DirectXUserGlobalSettings; null when it is not there.
    /// </summary>
    public static bool? ReadFlag(string? globals, string name)
    {
        if (string.IsNullOrEmpty(globals))
            return null;

        foreach (string entry in globals.Split(';', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            string[] parts = entry.Split('=', 2);
            if (parts.Length == 2 && string.Equals(parts[0], name, StringComparison.OrdinalIgnoreCase))
                return string.Equals(parts[1], "1", StringComparison.Ordinal);
        }

        return null;
    }

    /// <summary>
    /// The vendor from a PCI device id such as PCI\VEN_10DE&amp;DEV_2786.
    /// </summary>
    public static GpuVendor VendorOf(string? deviceId)
    {
        if (deviceId == null)
            return GpuVendor.Other;
        if (deviceId.Contains("VEN_10DE", StringComparison.OrdinalIgnoreCase))
            return GpuVendor.Nvidia;
        if (deviceId.Contains("VEN_1002", StringComparison.OrdinalIgnoreCase))
            return GpuVendor.Amd;
        return deviceId.Contains("VEN_8086", StringComparison.OrdinalIgnoreCase) ? GpuVendor.Intel : GpuVendor.Other;
    }

    /// <summary>
    /// GeForce RTX 40 and 50 series cards run DLSS Frame Generation.
    /// </summary>
    public static bool SupportsFrameGeneration(string name)
    {
        return FrameGenerationCard().IsMatch(name);
    }

    private static List<GraphicsCard> ReadCards()
    {
        List<GraphicsCard> cards = [];
        try
        {
            using ManagementObjectSearcher searcher = new ManagementObjectSearcher(VideoControllerQuery);
            using ManagementObjectCollection results = searcher.Get();
            foreach (ManagementBaseObject result in results)
            {
                using (result)
                {
                    string? name = (result["Name"] as string)?.Trim();
                    if (string.IsNullOrEmpty(name))
                        continue;

                    GpuVendor vendor = VendorOf(result["PNPDeviceID"] as string);
                    string? version = result["DriverVersion"] as string;
                    cards.Add(new GraphicsCard
                    {
                        Name = name,
                        Vendor = vendor,
                        DriverVersion = vendor == GpuVendor.Nvidia ? NvidiaDriverVersion.FromWindowsVersion(version) ?? version : version,
                        DriverDate = ParseDate(result["DriverDate"] as string),
                        SupportsFrameGeneration = vendor == GpuVendor.Nvidia && SupportsFrameGeneration(name)
                    });
                }
            }
        }
        catch (Exception exception) when (exception is ManagementException or COMException or UnauthorizedAccessException)
        {
        }

        return cards;
    }

    private static List<DisplayInfo> ReadDisplays()
    {
        try
        {
            return DisplayReader.Read();
        }
        catch (Exception exception) when (exception is EntryPointNotFoundException or DllNotFoundException)
        {
            return [];
        }
    }

    private static DateOnly? ParseDate(string? cimDate)
    {
        if (cimDate == null || cimDate.Length < 8)
            return null;
        return DateOnly.TryParseExact(cimDate[..8], "yyyyMMdd", CultureInfo.InvariantCulture, DateTimeStyles.None, out DateOnly date) ? date : null;
    }

    private static object? ReadMachineValue(string keyPath, string valueName)
    {
        try
        {
            using RegistryKey? key = Registry.LocalMachine.OpenSubKey(keyPath);
            return key?.GetValue(valueName);
        }
        catch (Exception exception) when (exception is UnauthorizedAccessException or System.Security.SecurityException or IOException)
        {
            return null;
        }
    }

    [GeneratedRegex(@"\bRTX\s*(40|50)\d0\b", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex FrameGenerationCard();
    #endregion
}
