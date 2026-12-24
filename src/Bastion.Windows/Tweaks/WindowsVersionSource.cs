using System.Globalization;
using Bastion.Core.Interfaces;
using Bastion.Core.Models;
using Microsoft.Win32;

namespace Bastion.Windows.Tweaks;

/// <summary>
/// The build number and EditionID from HKLM\SOFTWARE\Microsoft\Windows NT\CurrentVersion.
/// </summary>
public sealed class WindowsVersionSource : IWindowsVersionSource
{
    #region Constants
    private const string CurrentVersionKeyPath = @"SOFTWARE\Microsoft\Windows NT\CurrentVersion";
    #endregion

    #region Public Methods
    public WindowsVersion Read()
    {
        using RegistryKey baseKey = RegistryKey.OpenBaseKey(RegistryHive.LocalMachine, RegistryView.Registry64);
        using RegistryKey? key = baseKey.OpenSubKey(CurrentVersionKeyPath);
        string? buildText = key?.GetValue("CurrentBuildNumber") as string;
        int build = int.TryParse(buildText, NumberStyles.None, CultureInfo.InvariantCulture, out int parsed) ? parsed : Environment.OSVersion.Version.Build;
        string edition = key?.GetValue("EditionID") as string ?? string.Empty;
        return new WindowsVersion(build, edition);
    }
    #endregion
}
