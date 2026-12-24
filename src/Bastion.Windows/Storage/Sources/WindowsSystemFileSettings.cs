using System.Management;
using Bastion.Core.Interfaces;
using Bastion.Core.Models;
using Microsoft.Win32;

namespace Bastion.Windows.Storage.Sources;

/// <summary>
/// Reads page file usage from WMI (Win32_PageFileUsage, in megabytes) and whether
/// hibernation and fast startup are on from the registry.
/// </summary>
public sealed class WindowsSystemFileSettings : ISystemFileSettings
{
    #region Constants
    private const long Megabyte = 1024 * 1024;
    private const string PageFileQuery = "SELECT Name, AllocatedBaseSize, CurrentUsage, PeakUsage FROM Win32_PageFileUsage";
    private const string PowerKeyPath = @"SYSTEM\CurrentControlSet\Control\Power";
    private const string SessionPowerKeyPath = @"SYSTEM\CurrentControlSet\Control\Session Manager\Power";
    #endregion

    #region Public Methods
    public IReadOnlyList<PageFileUsage> GetPageFiles()
    {
        List<PageFileUsage> pageFiles = [];
        using ManagementObjectSearcher searcher = new ManagementObjectSearcher(PageFileQuery);
        using ManagementObjectCollection results = searcher.Get();

        foreach (ManagementBaseObject result in results)
        {
            using (result)
            {
                string? name = result["Name"] as string;

                if (string.IsNullOrEmpty(name))
                    continue;

                pageFiles.Add(new PageFileUsage
                {
                    Path = name,
                    AllocatedSize = ToBytes(result["AllocatedBaseSize"]),
                    CurrentUsage = ToBytes(result["CurrentUsage"]),
                    PeakUsage = ToBytes(result["PeakUsage"])
                });
            }
        }

        return pageFiles;
    }

    public HibernationSettings GetHibernationSettings()
    {
        int? hibernateEnabled = RegistryValues.ReadInt(RegistryHive.LocalMachine, RegistryView.Registry64, PowerKeyPath, "HibernateEnabled")
            ?? RegistryValues.ReadInt(RegistryHive.LocalMachine, RegistryView.Registry64, PowerKeyPath, "HibernateEnabledDefault");
        int? fastStartupEnabled = RegistryValues.ReadInt(RegistryHive.LocalMachine, RegistryView.Registry64, SessionPowerKeyPath, "HiberbootEnabled");

        return new HibernationSettings
        {
            HibernationEnabled = hibernateEnabled == 1,
            FastStartupEnabled = fastStartupEnabled == 1,
            FileSize = HibernationFileSize()
        };
    }
    #endregion

    #region Static Methods
    private static long HibernationFileSize()
    {
        string? root = Path.GetPathRoot(Environment.SystemDirectory);

        if (root == null)
            return 0;

        try
        {
            FileInfo file = new FileInfo(Path.Join(root, "hiberfil.sys"));
            return file.Exists ? file.Length : 0;
        }
        catch (IOException)
        {
            return 0;
        }
        catch (UnauthorizedAccessException)
        {
            return 0;
        }
    }

    private static long ToBytes(object? megabytes)
    {
        return megabytes == null ? 0 : Convert.ToInt64(megabytes, System.Globalization.CultureInfo.InvariantCulture) * Megabyte;
    }
    #endregion
}
