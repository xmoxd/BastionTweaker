using Microsoft.Win32;

namespace Bastion.EndToEnd.Machine;

/// <summary>
/// Changes the Windows accent colour for the signed-in user the way the Colours page in
/// Settings does: the values Windows keeps for it, then the notice every window gets when a
/// colour setting changes. The checkpoint restore puts the old colour back after the run.
/// </summary>
public static class WindowsAccent
{
    #region Constants
    private const string AccentKey = @"Software\Microsoft\Windows\CurrentVersion\Explorer\Accent";
    private const string WindowManagerKey = @"Software\Microsoft\Windows\DWM";
    private const string ColourSetting = "ImmersiveColorSet";
    private const uint BroadcastWaitMilliseconds = 2000;
    #endregion

    #region Static Methods
    /// <summary>
    /// Sets the accent to the colour given as 0xRRGGBB and tells every window.
    /// </summary>
    public static void Set(int rgb)
    {
        int red = (rgb >> 16) & 0xFF;
        int green = (rgb >> 8) & 0xFF;
        int blue = rgb & 0xFF;
        // Windows keeps the accent as 0xAABBGGRR, and the frame colour as 0xAARRGGBB.
        int abgr = unchecked((int)0xFF000000) | (blue << 16) | (green << 8) | red;
        int argb = unchecked((int)0xFF000000) | (red << 16) | (green << 8) | blue;

        using (RegistryKey accent = Registry.CurrentUser.CreateSubKey(AccentKey))
        {
            accent.SetValue("AccentColorMenu", abgr, RegistryValueKind.DWord);
            accent.SetValue("StartColorMenu", abgr, RegistryValueKind.DWord);
        }

        using (RegistryKey frame = Registry.CurrentUser.CreateSubKey(WindowManagerKey))
        {
            frame.SetValue("AccentColor", abgr, RegistryValueKind.DWord);
            frame.SetValue("ColorizationColor", argb, RegistryValueKind.DWord);
            frame.SetValue("ColorizationAfterglow", argb, RegistryValueKind.DWord);
        }

        NativeMethods.SendMessageTimeoutW(NativeMethods.BroadcastWindow, NativeMethods.SettingChangeMessage, IntPtr.Zero, ColourSetting, NativeMethods.AbortIfHung, BroadcastWaitMilliseconds, out IntPtr _);
    }
    #endregion
}
