using Bastion.Core.Enums;
using Bastion.Core.Models;
using Bastion.Core.Services;
using Bastion.Presentation.ViewModels;
using Bastion.Tests.Fixtures;

namespace Bastion.Tests.Startup;

/// <summary>
/// Every startup change is journaled and can be undone; the undo is journaled too and
/// points back at the change it reverts.
/// </summary>
public sealed class StartupUndoTests : IDisposable
{
    #region Constants
    private const string FixtureName = "startup-machine";
    #endregion

    #region Fields
    private readonly StartupMachine machine = new StartupMachine(FixtureName);
    #endregion

    #region Public Methods
    [Fact]
    public async Task AJournaledChangeCanBeUndone()
    {
        StartupManager manager = machine.CreateManager(true);
        await manager.SetEnabledAsync("RegistryCurrentUser:Steam", false, TestContext.Current.CancellationToken);
        StartupChange change = Assert.Single(machine.Journal.ReadAll());

        StartupChangeResult result = await manager.UndoAsync(change.Id, TestContext.Current.CancellationToken);

        Assert.Equal(StartupChangeResult.Changed, result);
        Assert.Equal(2, machine.ReadApproval(RegistryRoot.CurrentUser, "Run", "Steam")![0]);
        StartupChange undo = machine.Journal.ReadAll().Single(entry => entry.Id != change.Id);
        Assert.Equal((change.Id, false, true), (undo.RevertsChangeId, undo.WasEnabled, undo.IsEnabled));
        Assert.True(manager.ReadAll().Single(entry => entry.Key == "Steam").IsEnabled);
    }
    #endregion

    #region Interface Implementations
    void IDisposable.Dispose()
    {
        ((IDisposable)machine).Dispose();
    }
    #endregion
}
