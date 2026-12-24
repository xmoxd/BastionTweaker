using Bastion.Core.Enums;

namespace Bastion.Core.Models;

/// <summary>
/// A program that starts when the user signs in, wherever it is registered, or a
/// third-party scheduled task that runs in the background.
/// </summary>
public sealed record StartupEntry
{
    #region Properties
    /// <summary>
    /// "Location:Key", stable across reads, so a change can name its entry.
    /// </summary>
    public required string Id { get; init; }

    /// <summary>
    /// The program's description from its file, or the entry's own name.
    /// </summary>
    public required string Name { get; init; }

    public required string Command { get; init; }

    /// <summary>
    /// The program the entry starts, when it can be told from the command.
    /// </summary>
    public string? ExecutablePath { get; init; }

    public string? Publisher { get; init; }

    public required StartupLocation Location { get; init; }

    /// <summary>
    /// The registry value name, the shortcut's file name or the task's path.
    /// </summary>
    public required string Key { get; init; }

    public bool IsEnabled { get; init; }

    /// <summary>
    /// Turning the entry off or on needs administrator rights.
    /// </summary>
    public bool NeedsAdministrator { get; init; }

    /// <summary>
    /// When a scheduled task runs; null for other entries.
    /// </summary>
    public TaskSchedule? Schedule { get; init; }

    public StartupGroup Group
    {
        get
        {
            return Location switch
            {
                StartupLocation.StartupFolderCurrentUser or StartupLocation.StartupFolderAllUsers => StartupGroup.StartupFolder,
                StartupLocation.ScheduledTask => StartupGroup.ScheduledTask,
                StartupLocation.BackgroundTask => StartupGroup.BackgroundTask,
                _ => StartupGroup.Registry
            };
        }
    }
    #endregion

    #region Static Methods
    public static string CreateId(StartupLocation location, string key)
    {
        return $"{location}:{key}";
    }
    #endregion
}
