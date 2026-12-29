using Microsoft.Win32;

namespace Bastion.EndToEnd.Machine;

/// <summary>
/// Where the setup program installs Bastion for all users, and where Bastion keeps its data,
/// as the app and the setup program define them.
/// </summary>
public static class BastionInstall
{
    #region Constants
    public const string UninstallKey = @"SOFTWARE\Microsoft\Windows\CurrentVersion\Uninstall\BastionTweaker_is1";
    // The entry the in-app installer of 0.5 and earlier wrote.
    public const string OlderUninstallKey = @"SOFTWARE\Microsoft\Windows\CurrentVersion\Uninstall\BastionTweaker";
    public const string ProtocolKey = @"SOFTWARE\Classes\bastion-tweaker";
    public const string NotificationKey = @"SOFTWARE\Classes\AppUserModelId\BastionTweaker.Bastion";
    public const string SignInTask = @"\Bastion Tweaker\Scan at sign-in";
    public const string WeeklyTask = @"\Bastion Tweaker\Weekly scan";
    public const string GameWatchTask = @"\Bastion Tweaker\Game sessions";
    #endregion

    #region Static Methods
    public static string Folder()
    {
        return Path.Join(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), "Bastion Tweaker");
    }

    public static string AppExe()
    {
        return Path.Join(Folder(), "BastionTweaker.exe");
    }

    public static string AgentExe()
    {
        return Path.Join(Folder(), "Bastion.Agent.exe");
    }

    public static string BackgroundExe()
    {
        return Path.Join(Folder(), "Bastion.Background.exe");
    }

    public static string Uninstaller()
    {
        return Path.Join(Folder(), "Uninstall", "unins000.exe");
    }

    public static string Shortcut()
    {
        return Path.Join(Environment.GetFolderPath(Environment.SpecialFolder.CommonPrograms), "Bastion Tweaker.lnk");
    }

    public static string DesktopShortcut()
    {
        return Path.Join(Environment.GetFolderPath(Environment.SpecialFolder.CommonDesktopDirectory), "Bastion Tweaker.lnk");
    }

    /// <summary>
    /// Installed by the setup program, or by the Settings page of 0.5 and earlier.
    /// </summary>
    public static bool IsInstalled()
    {
        return File.Exists(AppExe()) && (RegistryProbe.KeyExists(RegistryHive.LocalMachine, UninstallKey) || RegistryProbe.KeyExists(RegistryHive.LocalMachine, OlderUninstallKey));
    }

    /// <summary>
    /// The version Installed apps shows, or null when the setup program did not install it.
    /// </summary>
    public static string? InstalledVersion()
    {
        return RegistryProbe.Read(RegistryHive.LocalMachine, UninstallKey, "DisplayVersion") as string;
    }

    /// <summary>
    /// Bastion's data folder, which only administrators and SYSTEM can change.
    /// </summary>
    public static string DataFolder()
    {
        return Path.Join(Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData), "Bastion Tweaker");
    }

    /// <summary>
    /// A file in the data folder, wherever below it the app keeps it, or null.
    /// </summary>
    public static string? DataFile(string fileName)
    {
        return Directory.Exists(DataFolder()) ? Directory.EnumerateFiles(DataFolder(), fileName, SearchOption.AllDirectories).FirstOrDefault() : null;
    }

    public static string ReadDataFile(string fileName)
    {
        string? path = DataFile(fileName);
        return path == null ? string.Empty : File.ReadAllText(path);
    }
    #endregion
}
