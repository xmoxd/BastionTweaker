using Bastion.Core.Enums;
using Bastion.Core.Models;
using Bastion.Core.Services;
using Bastion.Presentation.ViewModels;
using Bastion.Tests.Fixtures;

namespace Bastion.Tests.Startup;

/// <summary>
/// Startup folder items are turned off and on through Task Manager's StartupApproved value;
/// the shortcut itself is never touched.
/// </summary>
public sealed class StartupFolderTests : IDisposable
{
    #region Constants
    private const string FixtureName = "startup-machine";
    #endregion

    #region Fields
    private readonly StartupMachine machine = new StartupMachine(FixtureName);
    #endregion

    #region Public Methods
    [Fact]
    public async Task AStartupFolderItemIsTurnedOffWithoutTouchingTheShortcut()
    {
        StartupViewModel startup = await machine.LoadAsync(true);

        StartupMachine.Row(startup, "Notes").IsEnabled = false;

        Assert.Equal(3, machine.ReadApproval(RegistryRoot.CurrentUser, "StartupFolder", "Notes.lnk")![0]);
        Assert.True(File.Exists(Path.Join(machine.StartupFolders.CurrentUser, "Notes.lnk")));
        Assert.Equal("StartupFolderCurrentUser:Notes.lnk", Assert.Single(machine.Journal.ReadAll()).EntryId);
    }

    [Fact]
    public async Task AShortcutShowsTheArgumentsItPassesAndIsFoundByThem()
    {
        File.WriteAllText(Path.Join(machine.StartupFolders.CurrentUser, "Sync.lnk"), "shortcut");
        machine.Shortcuts.Targets["Sync.lnk"] = new ShortcutTarget(@"C:\Tools\sync.exe", "--tray --profile work");
        StartupViewModel startup = await machine.LoadAsync(true);

        Assert.Equal("\"C:\\Tools\\sync.exe\" --tray --profile work", StartupMachine.Row(startup, "Sync").Command);

        startup.SearchText = "profile work";

        Assert.Equal(["Sync"], startup.Groups.SelectMany(group => group.Entries).Select(row => row.Name));
    }
    #endregion

    #region Interface Implementations
    void IDisposable.Dispose()
    {
        ((IDisposable)machine).Dispose();
    }
    #endregion
}
