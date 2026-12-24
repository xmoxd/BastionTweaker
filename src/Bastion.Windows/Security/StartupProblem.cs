using Windows.Win32;
using Windows.Win32.Foundation;
using Windows.Win32.UI.WindowsAndMessaging;

namespace Bastion.Windows.Security;

/// <summary>
/// Tells the user why Bastion stopped before its window could open.
/// </summary>
public static class StartupProblem
{
    #region Static Methods
    public static void Show(string title, string message)
    {
        PInvoke.MessageBox(HWND.Null, message, title, MESSAGEBOX_STYLE.MB_OK | MESSAGEBOX_STYLE.MB_ICONERROR);
    }
    #endregion
}
