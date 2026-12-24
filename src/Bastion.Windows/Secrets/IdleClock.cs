using Windows.Win32;
using Windows.Win32.UI.Input.KeyboardAndMouse;

namespace Bastion.Windows.Secrets;

/// <summary>
/// How long since the person last used the keyboard or mouse anywhere in their session.
/// </summary>
public static unsafe class IdleClock
{
    #region Static Methods
    public static TimeSpan SinceLastInput()
    {
        LASTINPUTINFO information = new LASTINPUTINFO { cbSize = (uint)sizeof(LASTINPUTINFO) };

        if (!PInvoke.GetLastInputInfo(ref information))
            return TimeSpan.Zero;

        // Both counts wrap after 49.7 days; unsigned subtraction keeps the difference right.
        uint elapsed = unchecked((uint)Environment.TickCount - information.dwTime);
        return TimeSpan.FromMilliseconds(elapsed);
    }
    #endregion
}
