using Windows.Win32;
using Windows.Win32.Foundation;
using Windows.Win32.UI.WindowsAndMessaging;

namespace Bastion.Windows.Secrets;

/// <summary>
/// Keeps a window out of screenshots, screen recording and screen sharing while it shows
/// the vault. Windows then shows nothing where the window is in any capture.
/// </summary>
public static class WindowCapture
{
    #region Static Methods
    public static bool SetExcluded(nint window, bool excluded)
    {
        return PInvoke.SetWindowDisplayAffinity((HWND)window, excluded ? WINDOW_DISPLAY_AFFINITY.WDA_EXCLUDEFROMCAPTURE : WINDOW_DISPLAY_AFFINITY.WDA_NONE);
    }
    #endregion
}
