using Bastion.Core.Enums;
using Bastion.Core.Models;
using Bastion.Core.Services;
using Bastion.Presentation.ViewModels;
using Bastion.Tests.Fixtures;

namespace Bastion.Tests.Startup;

/// <summary>
/// Reading startup entries into their groups. Every entry shows its name, publisher,
/// where it starts from and whether it is on; search narrows every group.
/// </summary>
public sealed class StartupListTests : IDisposable
{
    #region Constants
    private const string FixtureName = "startup-machine";
    #endregion

    #region Fields
    private readonly StartupMachine machine = new StartupMachine(FixtureName);
    #endregion

    #region Public Methods
    [Fact]
    public async Task EveryEntryIsReadIntoItsGroupWithItsStateAndSource()
    {
        StartupViewModel startup = await machine.LoadAsync(true);

        Assert.Equal(["Contoso tray", "Fabrikam Chat", "Litware Helper", "Steam"], startup.Groups[0].Entries.Select(row => row.Name));
        StartupEntryViewModel steam = StartupMachine.Row(startup, "Steam");
        Assert.Equal(("Valve Corporation", "Registry, this user", true), (steam.Publisher, steam.SourceText, steam.IsEnabled));
        StartupEntryViewModel chat = StartupMachine.Row(startup, "Fabrikam Chat");
        Assert.Equal(("Unknown publisher", false), (chat.Publisher, chat.IsEnabled));
        StartupEntryViewModel security = StartupMachine.Row(startup, "Contoso tray");
        Assert.Equal(("Contoso Ltd", "Registry, all users", true), (security.Publisher, security.SourceText, security.IsEnabled));
        StartupEntryViewModel helper = StartupMachine.Row(startup, "Litware Helper");
        Assert.Equal(("Registry, all users (32-bit)", false), (helper.SourceText, helper.IsEnabled));

        StartupEntryViewModel notes = Assert.Single(startup.Groups[1].Entries);
        Assert.Equal(("Notes", machine.Fixture.StartupItem("Notes.lnk").Target, "Startup folder, this user", true), (notes.Name, notes.Command, notes.SourceText, notes.IsEnabled));

        Assert.Equal(["ExitLag", "Samsung Magician"], startup.Groups[2].Entries.Select(row => row.Name));
        Assert.Equal(("Unknown publisher", "Scheduled task, at sign-in"), (StartupMachine.Row(startup, "ExitLag").Publisher, StartupMachine.Row(startup, "ExitLag").SourceText));
        Assert.Equal("SamsungMagician", StartupMachine.Row(startup, "Samsung Magician").Publisher);
        Assert.Equal("5 of 7 turned on", startup.CountText);
    }

    [Fact]
    public async Task SearchNarrowsEveryGroupAndSaysWhenNothingMatches()
    {
        StartupViewModel startup = await machine.LoadAsync(true);

        startup.SearchText = "valve";

        Assert.Equal(["Steam"], startup.Groups[0].Entries.Select(row => row.Name));
        Assert.False(startup.Groups[1].HasEntries);
        Assert.Equal("No startup apps match your search.", startup.Groups[1].EmptyText);
        Assert.Equal("5 of 7 turned on", startup.CountText);

        startup.SearchText = string.Empty;

        Assert.Equal(4, startup.Groups[0].Entries.Count);
    }
    #endregion

    #region Interface Implementations
    void IDisposable.Dispose()
    {
        ((IDisposable)machine).Dispose();
    }
    #endregion
}
