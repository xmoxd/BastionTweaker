using Bastion.Core.Enums;
using Bastion.Core.Interfaces;
using Bastion.Core.Models;

namespace Bastion.Windows.Startup;

/// <summary>
/// Scheduled tasks that start a program when the user signs in, and third-party tasks
/// that run in the background on another schedule. A task is turned off or on by
/// disabling or enabling it; its definition is never changed or deleted.
/// </summary>
public sealed class ScheduledTaskSource : IStartupSource
{
    #region Fields
    private readonly IScheduledTaskService taskService;
    private readonly IFileDescriber describer;
    #endregion

    public ScheduledTaskSource(IScheduledTaskService taskService, IFileDescriber describer)
    {
        this.taskService = taskService;
        this.describer = describer;
    }

    #region Public Methods
    public bool Reads(StartupLocation location)
    {
        return location == StartupLocation.ScheduledTask || location == StartupLocation.BackgroundTask;
    }

    public IReadOnlyList<StartupEntry> Read()
    {
        return taskService.GetTasks().Select(CreateEntry).ToList();
    }

    public void SetEnabled(StartupEntry entry, bool enabled)
    {
        taskService.SetEnabled(entry.Key, enabled);
    }
    #endregion

    #region Private Methods
    private StartupEntry CreateEntry(ScheduledTaskInfo task)
    {
        FileDescription? description = task.ExecutablePath != null ? describer.Describe(task.ExecutablePath) : null;
        string? publisher = string.IsNullOrWhiteSpace(description?.CompanyName) ? task.Author : description.CompanyName;
        StartupLocation location = task.Schedule == TaskSchedule.SignIn ? StartupLocation.ScheduledTask : StartupLocation.BackgroundTask;

        return new StartupEntry
        {
            Id = StartupEntry.CreateId(location, task.Path),
            Name = task.Name,
            Command = task.Command,
            ExecutablePath = task.ExecutablePath,
            Publisher = string.IsNullOrWhiteSpace(publisher) ? null : publisher,
            Location = location,
            Key = task.Path,
            IsEnabled = task.IsEnabled,
            NeedsAdministrator = task.NeedsAdministrator,
            Schedule = task.Schedule
        };
    }
    #endregion
}
