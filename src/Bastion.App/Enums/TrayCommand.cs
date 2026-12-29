namespace Bastion.App.Enums;

/// <summary>
/// The lines of the notification area icon's menu, by the id Windows gives back.
/// </summary>
public enum TrayCommand
{
    None,
    Open,
    LockVault,
    ScanNow,
    CheckForUpdates,
    Notifications,
    Settings,
    Quit
}
