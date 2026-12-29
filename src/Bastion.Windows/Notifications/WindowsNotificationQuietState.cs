using System.Runtime.InteropServices;
using Bastion.Core.Enums;
using Bastion.Core.Interfaces;

namespace Bastion.Windows.Notifications;

/// <summary>
/// Asks Windows whether it would hold notifications back now, as SHQueryUserNotificationState
/// tells: a full-screen game or app, a presentation, or quiet hours and Do not disturb.
/// </summary>
public sealed partial class WindowsNotificationQuietState : INotificationQuietState
{
    #region Constants
    private const int Busy = 2;
    private const int RunningFullScreen = 3;
    private const int PresentationMode = 4;
    private const int QuietTime = 6;
    #endregion

    #region Public Methods
    public NotificationQuiet Read()
    {
        if (QueryUserNotificationState(out int state) != 0)
            return NotificationQuiet.None;

        return state switch
        {
            Busy or RunningFullScreen or PresentationMode => NotificationQuiet.FullScreen,
            QuietTime => NotificationQuiet.DoNotDisturb,
            _ => NotificationQuiet.None
        };
    }
    #endregion

    #region Static Methods
    [LibraryImport("shell32.dll", EntryPoint = "SHQueryUserNotificationState")]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    private static partial int QueryUserNotificationState(out int state);
    #endregion
}
