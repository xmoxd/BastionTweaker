using Bastion.Core.Enums;
using Bastion.Windows.Startup;
using Microsoft.Win32;

namespace Bastion.Windows.Apps;

/// <summary>
/// The per-user Installed apps list of the account signed in to the desktop, read from
/// HKEY_USERS\&lt;its SID&gt;. Bastion may run as another administrator who approved the
/// elevation prompt; that account's own list is never read in its place.
/// </summary>
public static class DesktopUserUninstallKey
{
    #region Constants
    public const string UninstallKeyPath = @"SOFTWARE\Microsoft\Windows\CurrentVersion\Uninstall";
    #endregion

    #region Static Methods
    /// <summary>
    /// Where the desktop user's list lives under HKEY_USERS; null without a desktop user.
    /// </summary>
    public static string? Locate(string? desktopSid)
    {
        try
        {
            (RegistryHive hive, string path) = WindowsRegistryAccess.Resolve(RegistryRoot.CurrentUser, UninstallKeyPath, desktopSid);
            return hive == RegistryHive.Users ? path : null;
        }
        catch (UnauthorizedAccessException)
        {
            return null;
        }
    }

    /// <summary>
    /// Opens the desktop user's list for reading; null without a desktop user or when the
    /// key is missing or can't be read.
    /// </summary>
    public static RegistryKey? Open(string? desktopSid)
    {
        string? path = Locate(desktopSid);

        if (path == null)
            return null;

        try
        {
            using RegistryKey users = RegistryKey.OpenBaseKey(RegistryHive.Users, RegistryView.Registry64);
            return users.OpenSubKey(path);
        }
        catch (Exception exception) when (exception is UnauthorizedAccessException or System.Security.SecurityException or IOException)
        {
            return null;
        }
    }
    #endregion
}
