using System.Diagnostics;

namespace Bastion.EndToEnd.Machine;

/// <summary>
/// Locks the Windows session the way Windows+L does. Unlocking needs the password typed
/// on the lock screen, which only the host can do (through the virtual machine's
/// keyboard), so the step asks the host and waits for the desktop to come back.
/// </summary>
public static class SessionLock
{
    #region Static Methods
    public static void Lock()
    {
        if (!PersonalNativeMethods.LockWorkStation())
            throw new IOException("Windows did not lock the session.");
    }

    /// <summary>
    /// True while the lock screen is up: the input desktop is not the user's.
    /// </summary>
    public static bool IsLocked()
    {
        return !InputDesktop.IsDefault() || Process.GetProcessesByName("LogonUI").Length > 0;
    }
    #endregion
}
