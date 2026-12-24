using Bastion.Core.Enums;
using Bastion.Core.Interfaces;
using Bastion.Core.Models;
using Microsoft.Win32;

namespace Bastion.Windows.Apps;

/// <summary>
/// Reads the Uninstall keys of HKLM in the 64-bit and 32-bit views and of the account signed
/// in to the desktop (not the account Bastion runs as). Keys that can't be read are skipped.
/// </summary>
public sealed class WindowsUninstallRegistry : IUninstallRegistry
{
    #region Fields
    private readonly IDesktopUser desktopUser;
    #endregion

    public WindowsUninstallRegistry(IDesktopUser desktopUser)
    {
        this.desktopUser = desktopUser;
    }

    #region Public Methods
    public IReadOnlyList<UninstallEntry> ReadAll()
    {
        List<UninstallEntry> entries = [];
        Read(RegistryHive.LocalMachine, RegistryView.Registry64, UninstallScope.Machine64, entries);
        Read(RegistryHive.LocalMachine, RegistryView.Registry32, UninstallScope.Machine32, entries);

        using (RegistryKey? user = DesktopUserUninstallKey.Open(desktopUser.Find()?.Sid))
        {
            if (user != null)
                Read(user, UninstallScope.User, entries);
        }

        return entries;
    }
    #endregion

    #region Static Methods
    private static void Read(RegistryHive hive, RegistryView view, UninstallScope scope, List<UninstallEntry> entries)
    {
        try
        {
            using RegistryKey root = RegistryKey.OpenBaseKey(hive, view);
            using RegistryKey? uninstall = root.OpenSubKey(DesktopUserUninstallKey.UninstallKeyPath);

            if (uninstall != null)
                Read(uninstall, scope, entries);
        }
        catch (Exception exception) when (exception is UnauthorizedAccessException or System.Security.SecurityException or IOException)
        {
            return;
        }
    }

    private static void Read(RegistryKey uninstall, UninstallScope scope, List<UninstallEntry> entries)
    {
        try
        {
            foreach (string name in uninstall.GetSubKeyNames())
            {
                UninstallEntry? entry = ReadEntry(uninstall, name, scope);

                if (entry != null)
                    entries.Add(entry);
            }
        }
        catch (Exception exception) when (exception is UnauthorizedAccessException or System.Security.SecurityException or IOException)
        {
            return;
        }
    }

    private static UninstallEntry? ReadEntry(RegistryKey uninstall, string name, UninstallScope scope)
    {
        try
        {
            using RegistryKey? key = uninstall.OpenSubKey(name);

            if (key == null)
                return null;

            return new UninstallEntry
            {
                KeyName = name,
                Scope = scope,
                DisplayName = Text(key, "DisplayName"),
                Publisher = Text(key, "Publisher"),
                DisplayVersion = Text(key, "DisplayVersion"),
                InstallLocation = Text(key, "InstallLocation"),
                InstallDate = Text(key, "InstallDate"),
                EstimatedSizeKilobytes = Number(key, "EstimatedSize"),
                DisplayIcon = Text(key, "DisplayIcon"),
                UninstallString = Text(key, "UninstallString"),
                SystemComponent = Number(key, "SystemComponent") == 1,
                NoRemove = Number(key, "NoRemove") == 1,
                ParentKeyName = Text(key, "ParentKeyName"),
                ReleaseType = Text(key, "ReleaseType")
            };
        }
        catch (Exception exception) when (exception is UnauthorizedAccessException or System.Security.SecurityException or IOException)
        {
            return null;
        }
    }

    private static string? Text(RegistryKey key, string valueName)
    {
        return key.GetValue(valueName) as string;
    }

    private static int? Number(RegistryKey key, string valueName)
    {
        return key.GetValue(valueName) switch
        {
            int number => number,
            string text when int.TryParse(text, out int parsed) => parsed,
            _ => null
        };
    }
    #endregion
}
