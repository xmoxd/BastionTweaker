namespace Bastion.Core.Enums;

/// <summary>
/// The kind of system object an item definition points at.
/// </summary>
public enum ItemKind
{
    /// <summary>
    /// A folder whose size or contents Bastion reports on, such as a cache folder.
    /// </summary>
    Folder,

    /// <summary>
    /// A single file, such as the hibernation file.
    /// </summary>
    File,

    /// <summary>
    /// A Windows service, identified by its service name.
    /// </summary>
    Service,

    /// <summary>
    /// A program that starts at sign-in through a Run key or a Startup folder.
    /// </summary>
    StartupEntry,

    /// <summary>
    /// A scheduled task, identified by its full task path.
    /// </summary>
    ScheduledTask
}
