namespace Bastion.Presentation.Interfaces;

/// <summary>
/// Hands paths to Windows.
/// </summary>
public interface IShellLauncher
{
    /// <summary>
    /// Opens the folder that holds the path in File Explorer, with the item selected.
    /// </summary>
    public void ShowInFolder(string path);

    /// <summary>
    /// Opens an http or https address in the desktop user's browser, with their own rights.
    /// Anything else is ignored.
    /// </summary>
    public void OpenWebPage(string address);

    /// <summary>
    /// Opens a Windows settings page (ms-settings:), a Microsoft Store page (ms-windows-store:) or a game launcher's own link, such as
    /// steam://open/main, with the desktop user's own rights. Anything else is ignored.
    /// </summary>
    public void OpenAppLink(string address);

    /// <summary>
    /// True when Hyper-V Manager is installed.
    /// </summary>
    public bool CanOpenHyperVManager();

    /// <summary>
    /// Opens Hyper-V Manager, where checkpoints are deleted and merged safely.
    /// </summary>
    public void OpenHyperVManager();

    /// <summary>
    /// Opens the Nvidia app with the signed-in user's own rights, when it is installed.
    /// </summary>
    public void OpenNvidiaApp();
}
