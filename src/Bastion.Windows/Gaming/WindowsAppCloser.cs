using Bastion.Core.Interfaces;
using Windows.Win32;
using Windows.Win32.Foundation;
using Windows.Win32.UI.WindowsAndMessaging;

namespace Bastion.Windows.Gaming;

/// <summary>
/// Asks a program to close by sending WM_CLOSE to its visible top-level windows, the same as
/// pressing their close button. It never ends a process and opens none: a program with
/// unsaved work can still ask to save first.
/// </summary>
public sealed class WindowsAppCloser : IAppCloser
{
    #region Public Methods
    public bool AskToClose(int processId)
    {
        List<HWND> windows = FindTopLevelWindows(processId);
        foreach (HWND window in windows)
            PInvoke.PostMessage(window, PInvoke.WM_CLOSE, default, default);
        return windows.Count > 0;
    }
    #endregion

    #region Static Methods
    private static unsafe List<HWND> FindTopLevelWindows(int processId)
    {
        List<HWND> windows = [];
        PInvoke.EnumWindows((window, _) =>
        {
            uint owner;
            if (PInvoke.GetWindowThreadProcessId(window, &owner) != 0 && owner == processId && PInvoke.IsWindowVisible(window) && PInvoke.GetWindow(window, GET_WINDOW_CMD.GW_OWNER).IsNull)
                windows.Add(window);
            return true;
        }, default);
        return windows;
    }
    #endregion
}
