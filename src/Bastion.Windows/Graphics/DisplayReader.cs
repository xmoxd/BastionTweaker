using Bastion.Core.Enums;
using Bastion.Core.Models;
using Microsoft.Win32;
using Windows.Win32;
using Windows.Win32.Devices.Display;
using Windows.Win32.Foundation;
using Windows.Win32.Graphics.Gdi;

namespace Bastion.Windows.Graphics;

/// <summary>
/// The displays that are turned on, from Windows' display configuration: name, resolution,
/// current refresh rate, the highest refresh rate Windows offers at that resolution, HDR,
/// and what the display's EDID says about variable refresh. Only reads.
/// </summary>
public static unsafe class DisplayReader
{
    #region Constants
    private const string DisplayEnumKey = @"SYSTEM\CurrentControlSet\Enum\DISPLAY";
    private const string EdidValueName = "EDID";
    private const uint AdvancedColorSupported = 0x1;
    private const uint AdvancedColorEnabled = 0x2;
    #endregion

    #region Static Methods
    public static List<DisplayInfo> Read()
    {
        List<DisplayInfo> displays = [];
        if (PInvoke.GetDisplayConfigBufferSizes(QUERY_DISPLAY_CONFIG_FLAGS.QDC_ONLY_ACTIVE_PATHS, out uint pathCount, out uint modeCount) != WIN32_ERROR.ERROR_SUCCESS)
            return displays;

        DISPLAYCONFIG_PATH_INFO[] paths = new DISPLAYCONFIG_PATH_INFO[pathCount];
        DISPLAYCONFIG_MODE_INFO[] modes = new DISPLAYCONFIG_MODE_INFO[modeCount];
        fixed (DISPLAYCONFIG_PATH_INFO* pathPointer = paths)
        fixed (DISPLAYCONFIG_MODE_INFO* modePointer = modes)
        {
            if (PInvoke.QueryDisplayConfig(QUERY_DISPLAY_CONFIG_FLAGS.QDC_ONLY_ACTIVE_PATHS, &pathCount, pathPointer, &modeCount, modePointer, null) != WIN32_ERROR.ERROR_SUCCESS)
                return displays;
        }

        for (int index = 0; index < pathCount; index++)
        {
            DisplayInfo? display = Describe(paths[index], modes);
            if (display != null)
                displays.Add(display);
        }

        return displays;
    }

    private static DisplayInfo? Describe(DISPLAYCONFIG_PATH_INFO path, DISPLAYCONFIG_MODE_INFO[] modes)
    {
        DISPLAYCONFIG_TARGET_DEVICE_NAME target = new DISPLAYCONFIG_TARGET_DEVICE_NAME();
        target.header.type = DISPLAYCONFIG_DEVICE_INFO_TYPE.DISPLAYCONFIG_DEVICE_INFO_GET_TARGET_NAME;
        target.header.size = (uint)sizeof(DISPLAYCONFIG_TARGET_DEVICE_NAME);
        target.header.adapterId = path.targetInfo.adapterId;
        target.header.id = path.targetInfo.id;
        if (PInvoke.DisplayConfigGetDeviceInfo(&target.header) != 0)
            return null;

        DISPLAYCONFIG_SOURCE_DEVICE_NAME source = new DISPLAYCONFIG_SOURCE_DEVICE_NAME();
        source.header.type = DISPLAYCONFIG_DEVICE_INFO_TYPE.DISPLAYCONFIG_DEVICE_INFO_GET_SOURCE_NAME;
        source.header.size = (uint)sizeof(DISPLAYCONFIG_SOURCE_DEVICE_NAME);
        source.header.adapterId = path.sourceInfo.adapterId;
        source.header.id = path.sourceInfo.id;
        string? gdiName = PInvoke.DisplayConfigGetDeviceInfo(&source.header) == 0 ? source.viewGdiDeviceName.ToString() : null;

        DISPLAYCONFIG_GET_ADVANCED_COLOR_INFO color = new DISPLAYCONFIG_GET_ADVANCED_COLOR_INFO();
        color.header.type = DISPLAYCONFIG_DEVICE_INFO_TYPE.DISPLAYCONFIG_DEVICE_INFO_GET_ADVANCED_COLOR_INFO;
        color.header.size = (uint)sizeof(DISPLAYCONFIG_GET_ADVANCED_COLOR_INFO);
        color.header.adapterId = path.targetInfo.adapterId;
        color.header.id = path.targetInfo.id;
        bool colorRead = PInvoke.DisplayConfigGetDeviceInfo(&color.header) == 0;
        uint colorBits = colorRead ? color.Anonymous.value : 0;

        int width = 0;
        int height = 0;
        bool primary = false;
        uint sourceModeIndex = path.sourceInfo.Anonymous.modeInfoIdx;
        if (sourceModeIndex < modes.Length && modes[sourceModeIndex].infoType == DISPLAYCONFIG_MODE_INFO_TYPE.DISPLAYCONFIG_MODE_INFO_TYPE_SOURCE)
        {
            DISPLAYCONFIG_SOURCE_MODE mode = modes[sourceModeIndex].Anonymous.sourceMode;
            width = (int)mode.width;
            height = (int)mode.height;
            primary = mode.position.x == 0 && mode.position.y == 0;
        }

        DISPLAYCONFIG_RATIONAL rate = path.targetInfo.refreshRate;
        int refresh = rate.Denominator == 0 ? 0 : (int)Math.Round((double)rate.Numerator / rate.Denominator);
        int highest = Math.Max(refresh, gdiName == null ? 0 : HighestRefresh(gdiName, width, height));
        string devicePath = target.monitorDevicePath.ToString();
        (VariableRefreshSupport support, int? minimum, int? maximum) = EdidReader.ReadVariableRefresh(ReadEdid(devicePath));
        string name = target.monitorFriendlyDeviceName.ToString();
        bool builtIn = target.outputTechnology is DISPLAYCONFIG_VIDEO_OUTPUT_TECHNOLOGY.DISPLAYCONFIG_OUTPUT_TECHNOLOGY_INTERNAL or DISPLAYCONFIG_VIDEO_OUTPUT_TECHNOLOGY.DISPLAYCONFIG_OUTPUT_TECHNOLOGY_DISPLAYPORT_EMBEDDED or DISPLAYCONFIG_VIDEO_OUTPUT_TECHNOLOGY.DISPLAYCONFIG_OUTPUT_TECHNOLOGY_UDI_EMBEDDED;

        return new DisplayInfo
        {
            Name = string.IsNullOrWhiteSpace(name) ? (builtIn ? "Built-in display" : "Display") : name,
            IsPrimary = primary,
            IsBuiltIn = builtIn,
            Width = width,
            Height = height,
            RefreshHz = refresh,
            HighestRefreshHz = highest,
            VariableRefresh = support,
            VariableRefreshMinimumHz = minimum,
            VariableRefreshMaximumHz = maximum,
            HdrSupported = colorRead ? (colorBits & AdvancedColorSupported) != 0 : null,
            HdrOn = colorRead ? (colorBits & AdvancedColorEnabled) != 0 : null
        };
    }

    private static int HighestRefresh(string gdiName, int width, int height)
    {
        int highest = 0;
        DEVMODEW mode = new DEVMODEW { dmSize = (ushort)sizeof(DEVMODEW) };
        for (uint index = 0; PInvoke.EnumDisplaySettings(gdiName, (ENUM_DISPLAY_SETTINGS_MODE)index, ref mode); index++)
        {
            if (mode.dmPelsWidth == width && mode.dmPelsHeight == height)
                highest = Math.Max(highest, (int)mode.dmDisplayFrequency);
        }

        return highest;
    }

    /// <summary>
    /// The EDID Windows keeps for the monitor, from \\?\DISPLAY#VEN#INSTANCE#{class}.
    /// </summary>
    private static byte[]? ReadEdid(string devicePath)
    {
        string[] parts = devicePath.Split('#');
        if (parts.Length < 3)
            return null;

        try
        {
            using RegistryKey? key = Registry.LocalMachine.OpenSubKey($@"{DisplayEnumKey}\{parts[1]}\{parts[2]}\Device Parameters");
            return key?.GetValue(EdidValueName) as byte[];
        }
        catch (Exception exception) when (exception is UnauthorizedAccessException or System.Security.SecurityException or IOException)
        {
            return null;
        }
    }
    #endregion
}
