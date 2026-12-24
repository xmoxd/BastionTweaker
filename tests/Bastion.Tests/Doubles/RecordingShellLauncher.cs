using Bastion.Presentation.Interfaces;

namespace Bastion.Tests.Doubles;

/// <summary>
/// Records the paths that would be shown in File Explorer and the web pages and app links
/// that would open.
/// </summary>
public sealed class RecordingShellLauncher : IShellLauncher
{
    #region Properties
    public List<string> Shown { get; } = [];

    public List<string> WebPages { get; } = [];

    public List<string> AppLinks { get; } = [];

    public bool HasHyperVManager { get; set; }

    public int HyperVManagerOpened { get; private set; }

    public int NvidiaAppOpened { get; private set; }
    #endregion

    #region Public Methods
    public void ShowInFolder(string path)
    {
        Shown.Add(path);
    }

    public void OpenWebPage(string address)
    {
        WebPages.Add(address);
    }

    public void OpenAppLink(string address)
    {
        AppLinks.Add(address);
    }

    public bool CanOpenHyperVManager()
    {
        return HasHyperVManager;
    }

    public void OpenHyperVManager()
    {
        HyperVManagerOpened++;
    }

    public void OpenNvidiaApp()
    {
        NvidiaAppOpened++;
    }
    #endregion
}
