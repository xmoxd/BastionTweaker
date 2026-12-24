namespace Bastion.Core.Enums;

/// <summary>
/// Where a startup entry is registered.
/// </summary>
public enum StartupLocation
{
    /// <summary>
    /// HKCU\Software\Microsoft\Windows\CurrentVersion\Run.
    /// </summary>
    RegistryCurrentUser,

    /// <summary>
    /// HKLM\Software\Microsoft\Windows\CurrentVersion\Run.
    /// </summary>
    RegistryAllUsers,

    /// <summary>
    /// HKLM\Software\WOW6432Node\Microsoft\Windows\CurrentVersion\Run, for 32-bit programs.
    /// </summary>
    RegistryAllUsers32,

    StartupFolderCurrentUser,

    StartupFolderAllUsers,

    /// <summary>
    /// A scheduled task with a sign-in trigger.
    /// </summary>
    ScheduledTask,
    BackgroundTask
}
