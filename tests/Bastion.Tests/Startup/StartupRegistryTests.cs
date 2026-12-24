using Bastion.Core.Enums;
using Bastion.Core.Models;
using Bastion.Core.Services;
using Bastion.Presentation.ViewModels;
using Bastion.Tests.Fixtures;

namespace Bastion.Tests.Startup;

/// <summary>
/// Run key entries are turned off and on through Task Manager's StartupApproved values and
/// never deleted. The app runs as administrator and changes every entry itself; without
/// administrator rights an entry that needs them goes to the elevated agent, and when that
/// is not possible the toggle goes back and says why.
/// </summary>
public sealed class StartupRegistryTests : IDisposable
{
    #region Constants
    private const string FixtureName = "startup-machine";
    #endregion

    #region Fields
    private readonly StartupMachine machine = new StartupMachine(FixtureName);
    #endregion

    #region Public Methods
    [Fact]
    public async Task TurningARunEntryOffAndOnUsesTaskManagersValueAndKeepsTheEntry()
    {
        StartupViewModel startup = await machine.LoadAsync(true);
        StartupEntryViewModel steam = StartupMachine.Row(startup, "Steam");

        steam.IsEnabled = false;

        byte[] off = machine.ReadApproval(RegistryRoot.CurrentUser, "Run", "Steam")!;
        Assert.Equal(12, off.Length);
        Assert.Equal(3, off[0]);
        Assert.Equal(machine.Now.ToFileTime(), BitConverter.ToInt64(off, 4));
        Assert.Contains(machine.ReadRunValues(RegistryRoot.CurrentUser), value => value.Name == "Steam");
        StartupChange change = Assert.Single(machine.Journal.ReadAll());
        Assert.Equal(("RegistryCurrentUser:Steam", "Steam", true, false), (change.EntryId, change.EntryName, change.WasEnabled, change.IsEnabled));
        Assert.Equal("4 of 7 turned on", startup.CountText);

        steam.IsEnabled = true;

        Assert.Equal([2, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0], machine.ReadApproval(RegistryRoot.CurrentUser, "Run", "Steam"));
        Assert.Equal(2, machine.Journal.ReadAll().Count);
        Assert.Empty(machine.Agent.Runs);
        Assert.False(startup.HasMessage);
    }

    [Fact]
    public async Task AsAdministratorTheAppChangesAnAllUsersEntryItself()
    {
        StartupViewModel startup = await machine.LoadAsync(true);
        StartupEntryViewModel security = StartupMachine.Row(startup, "Contoso tray");

        security.IsEnabled = false;

        Assert.Empty(machine.Agent.Runs);
        Assert.Equal(3, machine.ReadApproval(RegistryRoot.LocalMachine, "Run", "ContosoTray")![0]);
        Assert.Equal("RegistryAllUsers:ContosoTray", Assert.Single(machine.Journal.ReadAll()).EntryId);
        Assert.False(security.IsEnabled);
        Assert.False(startup.HasMessage);
    }

    [Fact]
    public async Task WithoutAdministratorRightsTheToggleGoesBackAndSaysWhy()
    {
        machine.Agent.Result = ElevatedRunResult.Unavailable;
        StartupViewModel startup = await machine.LoadAsync(false);
        StartupEntryViewModel helper = StartupMachine.Row(startup, "Litware Helper");

        helper.IsEnabled = true;

        Assert.False(helper.IsEnabled);
        Assert.True(helper.CanToggle);
        Assert.Equal("Litware Helper was not changed: Bastion is not running as administrator. Close it and open it again.", startup.MessageText);
        Assert.Equal(0, machine.Registry.WriteCount);
        Assert.Empty(machine.Journal.ReadAll());
    }

    [Fact]
    public async Task WithoutAdministratorRightsAWriteWindowsRefusesIsHandedToTheElevatedAgent()
    {
        machine.Registry.RefusedRoots.Add(RegistryRoot.CurrentUser);
        StartupViewModel startup = await machine.LoadAsync(false);

        StartupMachine.Row(startup, "Steam").IsEnabled = false;

        Assert.Equal(["startup", "set", "RegistryCurrentUser:Steam", "off"], Assert.Single(machine.Agent.Runs));
        Assert.Empty(machine.Journal.ReadAll());
    }

    [Fact]
    public async Task TheElevatedAgentChangesAllUsersEntriesItselfAndJournalsThem()
    {
        StartupManager elevated = machine.CreateManager(true);

        StartupChangeResult result = await elevated.SetEnabledAsync("RegistryAllUsers:ContosoTray", false, TestContext.Current.CancellationToken);

        Assert.Equal(StartupChangeResult.Changed, result);
        Assert.Equal(3, machine.ReadApproval(RegistryRoot.LocalMachine, "Run", "ContosoTray")![0]);
        Assert.Equal("RegistryAllUsers:ContosoTray", Assert.Single(machine.Journal.ReadAll()).EntryId);
        Assert.Empty(machine.Agent.Runs);
    }
    #endregion

    #region Interface Implementations
    void IDisposable.Dispose()
    {
        ((IDisposable)machine).Dispose();
    }
    #endregion
}
