using Bastion.Core.Enums;

namespace Bastion.Core.Models;

/// <summary>
/// A scheduled task that starts a program when the user signs in.
/// </summary>
public sealed record ScheduledTaskInfo
{
    #region Properties
    /// <summary>
    /// The task's full path, such as \Samsung Magician.
    /// </summary>
    public required string Path { get; init; }

    public required string Name { get; init; }

    public required string Command { get; init; }

    public string? ExecutablePath { get; init; }

    public string? Author { get; init; }

    public bool IsEnabled { get; init; }

    /// <summary>
    /// The task runs with the highest rights or for another account, so changing it needs
    /// administrator rights.
    /// </summary>
    public bool NeedsAdministrator { get; init; }

    /// <summary>
    /// When the task runs: at sign-in for a startup app, otherwise in the background.
    /// </summary>
    public TaskSchedule Schedule { get; init; }
    #endregion
}
