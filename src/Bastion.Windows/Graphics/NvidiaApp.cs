using Microsoft.Win32;

namespace Bastion.Windows.Graphics;

/// <summary>
/// Finds the Nvidia app from its Uninstall entry in the machine's list. Bastion only opens
/// it; when it is not installed the page hides the button and says so, and no web page is
/// opened instead.
/// </summary>
public static class NvidiaApp
{
    #region Constants
    private const string UninstallKey = @"SOFTWARE\Microsoft\Windows\CurrentVersion\Uninstall";
    private const string DisplayName = "NVIDIA app";
    #endregion

    #region Static Fields
    private static readonly string[] programPaths = [@"CEF\NVIDIA App.exe", @"NVIDIA App.exe"];
    #endregion

    #region Static Methods
    /// <summary>
    /// The app's program, or null when it is not installed.
    /// </summary>
    public static string? Find()
    {
        try
        {
            using RegistryKey machine = RegistryKey.OpenBaseKey(RegistryHive.LocalMachine, RegistryView.Registry64);
            using RegistryKey? uninstall = machine.OpenSubKey(UninstallKey);
            if (uninstall == null)
                return null;

            foreach (string name in uninstall.GetSubKeyNames())
            {
                using RegistryKey? entry = uninstall.OpenSubKey(name);
                if (!string.Equals(entry?.GetValue("DisplayName") as string, DisplayName, StringComparison.OrdinalIgnoreCase))
                    continue;

                string? folder = entry?.GetValue("InstallLocation") as string;
                if (string.IsNullOrWhiteSpace(folder) || !Path.IsPathFullyQualified(folder))
                    continue;

                foreach (string relative in programPaths)
                {
                    string program = Path.Join(folder.Trim('"'), relative);
                    if (File.Exists(program))
                        return program;
                }
            }
        }
        catch (Exception exception) when (exception is UnauthorizedAccessException or System.Security.SecurityException or IOException)
        {
        }

        return null;
    }
    #endregion
}
