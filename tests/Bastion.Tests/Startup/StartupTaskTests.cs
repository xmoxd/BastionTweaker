using Bastion.Core.Enums;
using Bastion.Core.Models;
using Bastion.Core.Services;
using Bastion.Presentation.ViewModels;
using Bastion.Tests.Fixtures;

namespace Bastion.Tests.Startup;

/// <summary>
/// Sign-in tasks are disabled and enabled, never deleted. As administrator the app changes
/// them all itself; without it, a task that needs administrator rights goes to the agent.
/// </summary>
public sealed class StartupTaskTests : IDisposable
{
    #region Constants
    private const string FixtureName = "startup-machine";
    #endregion

    #region Fields
    private readonly StartupMachine machine = new StartupMachine(FixtureName);
    #endregion

    #region Public Methods
    [Fact]
    public async Task AsAdministratorScheduledTasksAreDisabledNeverDeleted()
    {
        StartupViewModel startup = await machine.LoadAsync(true);

        StartupMachine.Row(startup, "ExitLag").IsEnabled = false;
        StartupMachine.Row(startup, "Samsung Magician").IsEnabled = false;

        Assert.Equal([(@"\ExitLag", false), (@"\Samsung Magician", false)], machine.Tasks.Changes);
        Assert.Equal(2, machine.Tasks.Tasks.Count);
        Assert.All(machine.Journal.ReadAll(), change => Assert.Equal(StartupLocation.ScheduledTask, change.Location));
        Assert.Empty(machine.Agent.Runs);
    }

    [Fact]
    public async Task WithoutAdministratorRightsATaskThatNeedsThemGoesToTheAgent()
    {
        StartupViewModel startup = await machine.LoadAsync(false);

        StartupMachine.Row(startup, "ExitLag").IsEnabled = false;
        StartupMachine.Row(startup, "Samsung Magician").IsEnabled = false;

        Assert.Equal([(@"\ExitLag", false)], machine.Tasks.Changes);
        Assert.Equal(StartupLocation.ScheduledTask, Assert.Single(machine.Journal.ReadAll()).Location);
        Assert.Equal(["startup", "set", @"ScheduledTask:\Samsung Magician", "off"], Assert.Single(machine.Agent.Runs));
    }

    [Fact]
    public async Task ATaskThatDoesNotRunAtSignInIsListedUnderBackgroundTasksWithItsSchedule()
    {
        machine.Tasks.Tasks.Add(new ScheduledTaskInfo { Path = @"\Contoso Updater", Name = "Contoso Updater", Command = @"C:\Program Files\Contoso\update.exe", Author = "Contoso", IsEnabled = true, Schedule = TaskSchedule.Daily });
        StartupViewModel startup = await machine.LoadAsync(true);

        StartupGroupViewModel background = startup.Groups.Single(group => group.Group == StartupGroup.BackgroundTask);
        StartupEntryViewModel row = Assert.Single(background.Entries);
        Assert.Equal(("Contoso Updater", "Scheduled task, daily"), (row.Name, row.SourceText));
        Assert.DoesNotContain(startup.Groups.Single(group => group.Group == StartupGroup.ScheduledTask).Entries, entry => entry.Name == "Contoso Updater");

        row.IsEnabled = false;

        Assert.Equal((@"\Contoso Updater", false), machine.Tasks.Changes.Last());
        Assert.Equal(StartupLocation.BackgroundTask, Assert.Single(machine.Journal.ReadAll()).Location);
    }
    #endregion

    #region Interface Implementations
    void IDisposable.Dispose()
    {
        ((IDisposable)machine).Dispose();
    }
    #endregion
}
