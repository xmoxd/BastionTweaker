using System.Diagnostics;
using Bastion.Presentation.Interfaces;
using Bastion.Windows.Graphics;
using Bastion.Windows.Processes;

namespace Bastion.App.Services;

/// <summary>
/// Opens File Explorer at an item, selected. When the item is gone, the nearest folder
/// that still exists is opened instead. Web pages open in the user's browser, and only
/// addresses that start with https:// or http:// are opened, and app links only for Windows
/// settings pages, Microsoft Store pages and Steam. Bastion runs as administrator, so Explorer is
/// started with the signed-in user's own rights; if those cannot be had, Explorer is
/// started as before and hands the window to the running desktop, which has them.
/// </summary>
public sealed class ShellLauncher : IShellLauncher
{
    #region Constants
    private const string ExplorerFileName = "explorer.exe";
    private const string SettingsScheme = "ms-settings";
    private const string SteamScheme = "steam";
    private const string StoreScheme = "ms-windows-store";
    private const string ConsoleFileName = "mmc.exe";
    private const string HyperVManagerFileName = "virtmgmt.msc";
    #endregion

    #region Fields
    private readonly UserRightsLauncher launcher;
    #endregion

    public ShellLauncher(UserRightsLauncher launcher)
    {
        this.launcher = launcher;
    }

    #region Public Methods
    public void ShowInFolder(string path)
    {
        string arguments;

        if (File.Exists(path) || Directory.Exists(path))
        {
            arguments = $"/select,\"{path}\"";
        }
        else
        {
            string? folder = Path.GetDirectoryName(path);

            while (folder != null && !Directory.Exists(folder))
                folder = Path.GetDirectoryName(folder);

            if (folder == null)
                return;

            arguments = $"\"{folder}\"";
        }

        try
        {
            launcher.Start(ExplorerFileName, arguments);
        }
        catch (UserRightsUnavailableException)
        {
            using Process? explorer = Process.Start(new ProcessStartInfo { FileName = ExplorerFileName, Arguments = arguments, UseShellExecute = false });
        }
    }

    public void OpenWebPage(string address)
    {
        if (!Uri.TryCreate(address, UriKind.Absolute, out Uri? uri) || (uri.Scheme != Uri.UriSchemeHttps && uri.Scheme != Uri.UriSchemeHttp))
            return;

        string arguments = $"\"{uri.AbsoluteUri}\"";

        try
        {
            launcher.Start(ExplorerFileName, arguments);
        }
        catch (UserRightsUnavailableException)
        {
            using Process? explorer = Process.Start(new ProcessStartInfo { FileName = ExplorerFileName, Arguments = arguments, UseShellExecute = false });
        }
    }

    /// <summary>
    /// Only Windows settings pages, Microsoft Store pages and Steam's own links are opened.
    /// </summary>
    public void OpenAppLink(string address)
    {
        if (!Uri.TryCreate(address, UriKind.Absolute, out Uri? uri) || (!string.Equals(uri.Scheme, SettingsScheme, StringComparison.OrdinalIgnoreCase) && !string.Equals(uri.Scheme, SteamScheme, StringComparison.OrdinalIgnoreCase) && !string.Equals(uri.Scheme, StoreScheme, StringComparison.OrdinalIgnoreCase)))
            return;

        string arguments = $"\"{uri.OriginalString}\"";

        try
        {
            launcher.Start(ExplorerFileName, arguments);
        }
        catch (UserRightsUnavailableException)
        {
            using Process? explorer = Process.Start(new ProcessStartInfo { FileName = ExplorerFileName, Arguments = arguments, UseShellExecute = false });
        }
    }

    public bool CanOpenHyperVManager()
    {
        return File.Exists(Path.Join(Environment.SystemDirectory, HyperVManagerFileName));
    }

    /// <summary>
    /// Hyper-V Manager needs administrator rights, which Bastion already has, so it is started
    /// directly from the system folder by its full path.
    /// </summary>
    public void OpenHyperVManager()
    {
        string console = Path.Join(Environment.SystemDirectory, HyperVManagerFileName);

        if (!File.Exists(console))
            return;

        using Process? manager = Process.Start(new ProcessStartInfo { FileName = Path.Join(Environment.SystemDirectory, ConsoleFileName), Arguments = $"\"{console}\"", UseShellExecute = false });
    }

    /// <summary>
    /// The Nvidia app is started by the full path its uninstall entry gives, with the user's
    /// own rights only: it is never started as administrator.
    /// </summary>
    public void OpenNvidiaApp()
    {
        string? program = NvidiaApp.Find();

        if (program == null)
            return;

        try
        {
            launcher.Start(program, string.Empty);
        }
        catch (UserRightsUnavailableException)
        {
        }
    }
    #endregion
}
