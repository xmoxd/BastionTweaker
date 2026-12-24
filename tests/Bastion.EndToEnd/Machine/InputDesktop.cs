using System.Diagnostics;
using System.Runtime.InteropServices;

namespace Bastion.EndToEnd.Machine;

/// <summary>
/// Says where the keyboard and mouse go: which desktop takes input and which window is in
/// front. Windows refuses made-up input while a secure desktop, such as a consent prompt or
/// the lock screen, is in front, and the runner cannot see that screen to take a picture.
/// </summary>
public static class InputDesktop
{
    #region Constants
    private const int NameLength = 256;
    private const string DefaultDesktop = "Default";
    #endregion

    #region Static Methods
    public static string Describe()
    {
        return $"input desktop: {DesktopName()}; window in front: {ForegroundWindow()}";
    }

    /// <summary>
    /// Whether the ordinary desktop takes input, rather than a secure one.
    /// </summary>
    public static bool IsDefault()
    {
        return string.Equals(DesktopName(), DefaultDesktop, StringComparison.OrdinalIgnoreCase);
    }

    private static string DesktopName()
    {
        IntPtr desktop = NativeMethods.OpenInputDesktop(0, false, NativeMethods.DesktopReadObjects);

        // A desktop this account may not open is a secure one, such as Winlogon.
        if (desktop == IntPtr.Zero)
            return $"not readable (error {Marshal.GetLastWin32Error()}), so a secure desktop";

        try
        {
            char[] name = new char[NameLength];
            return NativeMethods.GetUserObjectInformationW(desktop, NativeMethods.ObjectName, name, name.Length * sizeof(char), out int _) ? new string(name).TrimEnd('\0') : "unknown";
        }
        finally
        {
            NativeMethods.CloseDesktop(desktop);
        }
    }

    private static string ForegroundWindow()
    {
        IntPtr window = NativeMethods.GetForegroundWindow();

        if (window == IntPtr.Zero)
            return "none";

        char[] className = new char[NameLength];
        int length = NativeMethods.GetClassNameW(window, className, className.Length);
        string process;

        if (NativeMethods.GetWindowThreadProcessId(window, out uint processId) == 0)
            return $"{new string(className, 0, length)} of an unknown process";

        try
        {
            using Process owner = Process.GetProcessById((int)processId);
            process = owner.ProcessName;
        }
        catch (ArgumentException)
        {
            process = "gone";
        }
        catch (InvalidOperationException)
        {
            process = "unknown";
        }

        return $"{new string(className, 0, length)} of {process} ({processId})";
    }
    #endregion
}
