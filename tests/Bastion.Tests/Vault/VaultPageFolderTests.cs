using Bastion.Core.Services;
using Bastion.Presentation.Enums;
using Bastion.Presentation.Models;
using Bastion.Presentation.Services;
using Bastion.Presentation.ViewModels;
using Bastion.Tests.Doubles;
using Bastion.Tests.Fixtures;
using Bastion.Vault.Crypto;
using Bastion.Vault.Enums;
using Bastion.Vault.Services;
using Bastion.Windows.Personal;
using Bastion.Windows.Settings;
using Bastion.Windows.Subscriptions;
using Bastion.Windows.Unlock;
using Bastion.Windows.UserFiles;

namespace Bastion.Tests.Vault;

/// <summary>
/// Folders on the Vault page: the list as a tree with counts, opening and closing a folder,
/// filtering, the New folder and Rename dialogs, the editor's Folder box, and deleting a
/// folder, which moves what it holds up a level, the right-click menus of the list, and
/// dragging items and folders onto a folder.
/// </summary>
public sealed class VaultPageFolderTests : IDisposable
{
    #region Constants
    private const string MasterPassword = "correct horse battery staple";
    #endregion

    #region Fields
    private readonly TemporaryFolder folder = new TemporaryFolder();
    private readonly FixedTimeProvider time = new FixedTimeProvider(new DateTimeOffset(2026, 12, 19, 12, 0, 0, TimeSpan.Zero)) { ManualTimers = true };
    private readonly MemoryVaultStorage storage = new MemoryVaultStorage();
    private readonly ScriptedDialogService dialogs = new ScriptedDialogService();
    private readonly RecordingShellLauncher launcher = new RecordingShellLauncher();
    private readonly FakeClipboard clipboardAccess = new FakeClipboard();
    private readonly VaultStore store;
    private readonly VaultViewModel page;
    #endregion

    public VaultPageFolderTests()
    {
        CurrentUserRights rights = new CurrentUserRights();
        store = new VaultStore(storage, time, () => KdfParameters.Minimum);
        ProtectedPersonalJournal journal = new ProtectedPersonalJournal(rights, TestResets.SetAside(), folder.PathOf(@"Local\Bastion\History"));
        FixedAppDataFolder appData = new FixedAppDataFolder(folder.CreateFolder("ProgramData"));
        AutoScanManager autoScan = new AutoScanManager(new SettingsStore(appData, TestResets.SetAside()), new FakeAutoScanScheduler(), new FakeUnlockMachine(), new PendingDeleteStore(appData, TestResets.SetAside()));
        ReminderPublisher reminders = new ReminderPublisher(new ProtectedSubscriptionStore(rights, TestResets.SetAside(), folder.PathOf(@"Local\Bastion\Subscriptions")), storage, autoScan, new ResourceFileStrings(), time);
        page = new VaultViewModel(store, new VaultLock(store, new FakeHelloSigner()), new ClipboardClearer(clipboardAccess, time), new FakeVaultPlatform(), new ScriptedFolderPicker(), dialogs, launcher, journal, new FakeScanSource(), reminders, new ResourceFileStrings(), time);
    }

    #region Public Methods
    [Fact]
    public async Task TheListShowsFoldersFirstThenItemsWithCountsAndIndentsAsync()
    {
        await CreateAsync();
        await NewFolderAsync(string.Empty, "Work");
        await NewFolderAsync("Work", "Clients");
        await AddPasswordAsync("GitHub", "Work");
        await AddPasswordAsync("Contoso", string.Empty);

        Assert.Equal(["Work", "Clients", "GitHub", "Contoso"], page.Rows.Select(row => row.ToString()));
        VaultFolderRowViewModel work = Assert.IsType<VaultFolderRowViewModel>(page.Rows[0]);
        VaultFolderRowViewModel clients = Assert.IsType<VaultFolderRowViewModel>(page.Rows[1]);
        Assert.Equal((0, 1, true), (work.Level, work.Count, work.IsOpen));
        Assert.Equal((1, 0), (clients.Level, clients.Count));
        Assert.Equal(1, ((VaultItemRowViewModel)page.Rows[2]).Level);
        Assert.Equal(0, ((VaultItemRowViewModel)page.Rows[3]).Level);
        Assert.Equal("2 items · 2 folders", page.CountText);

        page.SelectedRow = (VaultItemRowViewModel)page.Rows[2];
        Assert.StartsWith("Password · in Work · changed", page.Detail!.TypeLine);
    }

    [Fact]
    public async Task ClosingAFolderHidesWhatIsInsideItAsync()
    {
        await CreateAsync();
        await NewFolderAsync(string.Empty, "Work");
        await AddPasswordAsync("GitHub", "Work");
        await AddPasswordAsync("Contoso", string.Empty);
        VaultFolderRowViewModel work = (VaultFolderRowViewModel)page.Rows[0];

        page.ToggleFolder(work);
        Assert.False(work.IsOpen);
        Assert.Equal("\uE76C", work.ChevronGlyph);
        Assert.Equal(["Work", "Contoso"], page.Rows.Select(row => row.ToString()));

        page.ToggleFolder(work);
        Assert.Equal(["Work", "GitHub", "Contoso"], page.Rows.Select(row => row.ToString()));
    }

    [Fact]
    public async Task SearchingShowsOnlyTheFoldersThatHoldAMatchOpenedAsync()
    {
        await CreateAsync();
        await NewFolderAsync(string.Empty, "Work");
        await NewFolderAsync(string.Empty, "Shopping");
        await AddPasswordAsync("GitHub", "Work");
        await AddPasswordAsync("Northwind", "Shopping");
        page.ToggleFolder((VaultFolderRowViewModel)page.Rows.First(row => row.ToString() == "Work"));

        page.SearchText = "git";
        Assert.Equal(["Work", "GitHub"], page.Rows.Select(row => row.ToString()));
        Assert.Equal("1 item · 1 folder", page.CountText);

        // The folder closed before the search is closed again once the search is cleared.
        page.SearchText = string.Empty;
        Assert.Equal(["Shopping", "Northwind", "Work"], page.Rows.Select(row => row.ToString()));
    }

    [Fact]
    public async Task TheNewFolderDialogRefusesABadOrTakenNameAsync()
    {
        await CreateAsync();
        await NewFolderAsync(string.Empty, "Work");

        page.PrepareNewFolder(string.Empty);
        Assert.Equal("New folder", page.FolderDialogTitle);
        Assert.Equal(["Top of the list", "Work"], page.FolderParentChoices);
        page.FolderName = "a/b";
        Assert.False(await page.SaveFolderAsync());
        Assert.Equal("Use 1 to 100 characters, without \"/\".", page.FolderError);

        page.FolderName = " work ";
        Assert.False(await page.SaveFolderAsync());
        Assert.Equal("There is already a folder called work here.", page.FolderError);

        // Inside Work, the same name is free.
        page.FolderParentIndex = 1;
        Assert.True(await page.SaveFolderAsync());
        Assert.Equal(["Work", "Work/work"], store.Session!.Folders);
    }

    [Fact]
    public async Task RenamingAFolderKeepsItsItemsInItAsync()
    {
        await CreateAsync();
        await NewFolderAsync(string.Empty, "Work");
        await AddPasswordAsync("GitHub", "Work");

        page.PrepareRenameFolder("Work");
        Assert.Equal(("Rename folder", "Work", true), (page.FolderDialogTitle, page.FolderName, page.IsRenamingFolder));
        page.FolderName = "Fabrikam";
        Assert.True(await page.SaveFolderAsync());

        Assert.Equal(["Fabrikam", "GitHub"], page.Rows.Select(row => row.ToString()));
        Assert.Equal("Fabrikam", store.Session!.Entries.Single().Folder);
    }

    [Fact]
    public async Task TheEditorPutsAnItemInAFolderAndOpensItAsync()
    {
        await CreateAsync();
        await NewFolderAsync(string.Empty, "Work");
        page.ToggleFolder((VaultFolderRowViewModel)page.Rows[0]);

        page.AddItemCommand.Execute(VaultItemType.Password);
        Assert.Equal(["No folder", "Work"], page.Editor!.FolderChoices);
        page.Editor.Title = "GitHub";
        page.Editor.Password = "Sample-" + "Pass-" + "7310";
        page.Editor.FolderIndex = 1;
        await page.SaveEditorCommand.ExecuteAsync(null);

        // The folder opens so the saved item is in sight, and the item is open.
        Assert.Equal(["Work", "GitHub"], page.Rows.Select(row => row.ToString()));
        Assert.Equal("GitHub", page.SelectedRow!.Title);

        page.EditSelectedCommand.Execute(null);
        Assert.Equal(1, page.Editor!.FolderIndex);
        page.Editor.FolderIndex = 0;
        await page.SaveEditorCommand.ExecuteAsync(null);
        Assert.Equal(string.Empty, store.Session!.Entries.Single().Folder);
    }

    [Fact]
    public async Task DeletingAFolderAsksThenMovesWhatItHoldsUpAsync()
    {
        await CreateAsync();
        await NewFolderAsync(string.Empty, "Shopping");
        await NewFolderAsync("Shopping", "Contoso");
        await AddPasswordAsync("Northwind", "Shopping");
        await AddPasswordAsync("Fabrikam", "Shopping/Contoso");

        dialogs.Answer = false;
        await page.DeleteFolderAsync("Shopping");
        (string title, string message, string confirm, _) = dialogs.Asked.Single();
        Assert.Equal(("Delete the folder Shopping?", "Delete folder"), (title, confirm));
        Assert.StartsWith("Everything in it (2 items and 1 folder) moves up to the top of the list.", message);
        Assert.Equal(["Shopping", "Shopping/Contoso"], store.Session!.Folders);

        dialogs.Answer = true;
        await page.DeleteFolderAsync("Shopping");
        Assert.Equal(["Contoso"], store.Session.Folders);
        Assert.Equal(["Contoso", "Fabrikam", "Northwind"], page.Rows.Select(row => row.ToString()));
        Assert.Equal("2 items · 1 folder", page.CountText);
    }

    [Fact]
    public async Task AVaultWithOnlyAnEmptyFolderShowsTheListAsync()
    {
        await CreateAsync();
        Assert.True(page.IsVaultEmpty);

        await NewFolderAsync(string.Empty, "Work");
        Assert.False(page.IsVaultEmpty);
        Assert.False(page.HasNoMatches);
        Assert.Equal("0 items · 1 folder", page.CountText);
    }

    [Fact]
    public async Task TheFolderMenuMatchesTheDesignAsync()
    {
        await CreateAsync();
        await NewFolderAsync(string.Empty, "Work");

        IReadOnlyList<VaultMenuEntry> menu = page.FolderMenu(FolderRow("Work"));
        Assert.Equal(["New item here", "New folder inside", "-", "Rename", "Move to…", "-", "Expand everything inside", "Collapse everything inside", "-", "Delete folder…"], menu.Select(entry => entry.ToString()));
        Assert.Equal(["", "Ctrl+Shift+N", "", "F2", "", "", "", "", "", "Delete"], menu.Select(entry => entry.KeyText));
        Assert.Equal(["Password", "Access token", "Certificate", "Secure note", "File"], menu[0].Children.Select(entry => entry.Text));

        // New item here starts an item that is saved in the folder.
        await menu[0].Children[0].Run!();
        Assert.Equal("Work", page.Editor!.Folder);
        page.CancelEditorCommand.Execute(null);

        // Rename fills the folder dialog and asks the page to show it.
        int requested = 0;
        page.FolderDialogRequested += (sender, e) => requested++;
        await menu[3].Run!();
        Assert.Equal((1, "Rename folder", "Work"), (requested, page.FolderDialogTitle, page.FolderName));
    }

    [Fact]
    public async Task MoveToOffersEveryOtherFolderAndMovesTheFolderAsync()
    {
        await CreateAsync();
        await NewFolderAsync(string.Empty, "Work");
        await NewFolderAsync("Work", "Fabrikam");
        await NewFolderAsync("Work/Fabrikam", "Builds");
        await NewFolderAsync(string.Empty, "Shopping");
        await AddPasswordAsync("Fabrikam CI", "Work/Fabrikam");

        VaultMenuEntry moveTo = page.FolderMenu(FolderRow("Work/Fabrikam"))[4];
        Assert.Equal(["Top of the list", "Shopping", "Work"], moveTo.Children.Select(entry => entry.Text));
        Assert.Equal(("Current", false), (moveTo.Children[2].KeyText, moveTo.Children[2].IsEnabled));

        await moveTo.Children[1].Run!();
        Assert.Equal(["Shopping", "Shopping/Fabrikam", "Shopping/Fabrikam/Builds", "Work"], store.Session!.Folders.Order(StringComparer.Ordinal));
        Assert.Equal("Shopping/Fabrikam", store.Session.Entries.Single().Folder);

        // A folder of the same name already there stops the move with a notice.
        await NewFolderAsync("Work", "Fabrikam");
        await page.MoveFolderAsync("Shopping/Fabrikam", "Work");
        Assert.Equal(("Could not move it", "There is already a folder called Fabrikam here."), (page.NoticeTitle, page.NoticeText));
        Assert.Contains("Shopping/Fabrikam", store.Session.Folders);
    }

    [Fact]
    public async Task TheItemMenuCopiesOpensAndMovesAsync()
    {
        await CreateAsync();
        await NewFolderAsync(string.Empty, "Work");
        await NewFolderAsync("Work", "Fabrikam");
        await AddPasswordAsync("GitHub", "Work", "alex", "github.com");
        VaultItemRowViewModel github = ItemRow("GitHub");

        IReadOnlyList<VaultMenuEntry> menu = page.ItemMenu(github);
        Assert.Equal(["Copy username", "Copy password", "Open website", "-", "Edit", "Duplicate", "Move to folder", "Add to favourites", "-", "Delete"], menu.Select(entry => entry.ToString()));

        await menu[0].Run!();
        Assert.Equal("alex", clipboardAccess.Text);
        await menu[1].Run!();
        Assert.Equal("Sample-" + "Pass-" + "4410", clipboardAccess.Text);
        await menu[2].Run!();
        Assert.Equal(["https://github.com"], launcher.WebPages);

        VaultMenuEntry moveTo = menu[6];
        Assert.Equal(["Work", "Work › Fabrikam", "-", "No folder", "New folder…"], moveTo.Children.Select(entry => entry.ToString()));
        Assert.Equal("Current", moveTo.Children[0].KeyText);
        await moveTo.Children[1].Run!();
        Assert.Equal("Work/Fabrikam", store.Session!.Entries.Single().Folder);

        // New folder… makes a folder beside the item and moves the item into it.
        await page.ItemMenu(ItemRow("GitHub"))[6].Children[^1].Run!();
        Assert.Equal("Fabrikam", page.FolderParentChoices[page.FolderParentIndex].Split(" / ")[^1]);
        page.FolderName = "Builds";
        Assert.True(await page.SaveFolderAsync());
        Assert.Equal("Work/Fabrikam/Builds", store.Session.Entries.Single().Folder);

        // Favourites and delete work on the item that was right-clicked, which opens.
        await page.ItemMenu(ItemRow("GitHub"))[7].Run!();
        Assert.True(store.Session.Entries.Single().Favourite);
        Assert.Equal("Remove from favourites", page.ItemMenu(ItemRow("GitHub"))[7].Text);
    }

    [Fact]
    public async Task DuplicateSavesACopyInTheSameFolderAsync()
    {
        await CreateAsync();
        await NewFolderAsync(string.Empty, "Work");
        await AddPasswordAsync("GitHub", "Work", "alex", "github.com");

        await page.ItemMenu(ItemRow("GitHub"))[5].Run!();

        Assert.Equal(["GitHub", "GitHub (copy)"], store.Session!.Entries.Select(entry => entry.Title).Order(StringComparer.Ordinal));
        Assert.Equal("GitHub (copy)", page.SelectedRow!.Title);
        Assert.Equal("Work", page.SelectedRow.Folder);
        await page.ItemMenu(page.SelectedRow)[1].Run!();
        Assert.Equal("Sample-" + "Pass-" + "4410", clipboardAccess.Text);
    }

    [Fact]
    public async Task TheListMenuSortsAndOpensOrClosesEveryFolderAsync()
    {
        await CreateAsync();
        await NewFolderAsync(string.Empty, "Work");
        await NewFolderAsync("Work", "Fabrikam");
        await AddPasswordAsync("Contoso", string.Empty);
        time.Advance(TimeSpan.FromMinutes(1));
        await AddPasswordAsync("Northwind", string.Empty);

        IReadOnlyList<VaultMenuEntry> menu = page.ListMenu();
        Assert.Equal(["New folder", "New item", "-", "Expand all folders", "Collapse all folders", "-", "Sort by"], menu.Select(entry => entry.ToString()));
        Assert.Equal(["Name", "Last changed", "Type"], menu[6].Children.Select(entry => entry.Text));
        Assert.True(menu[6].Children[0].IsChecked);

        await menu[6].Children[1].Run!();
        Assert.Equal(VaultSortOrder.LastChanged, page.SortOrder);
        Assert.Equal(["Northwind", "Contoso"], page.Rows.OfType<VaultItemRowViewModel>().Select(row => row.Title));
        await page.ListMenu()[6].Children[0].Run!();
        Assert.Equal(["Contoso", "Northwind"], page.Rows.OfType<VaultItemRowViewModel>().Select(row => row.Title));

        await menu[4].Run!();
        Assert.Equal(["Work", "Contoso", "Northwind"], page.Rows.Select(row => row.ToString()));
        await menu[3].Run!();
        Assert.Equal(["Work", "Fabrikam", "Contoso", "Northwind"], page.Rows.Select(row => row.ToString()));
    }

    [Fact]
    public async Task AShortcutRunsTheMenuCommandThatShowsItAsync()
    {
        await CreateAsync();
        await NewFolderAsync(string.Empty, "Work");
        await AddPasswordAsync("GitHub", "Work");

        Assert.Equal("Delete folder…", page.ShortcutCommand(FolderRow("Work"), VaultMenuShortcut.Delete)!.Text);
        Assert.Equal("Delete", page.ShortcutCommand(ItemRow("GitHub"), VaultMenuShortcut.Delete)!.Text);
        Assert.Equal("New folder", page.ShortcutCommand(ItemRow("GitHub"), VaultMenuShortcut.NewFolder)!.Text);
        Assert.Equal("New folder inside", page.ShortcutCommand(FolderRow("Work"), VaultMenuShortcut.NewFolder)!.Text);
        Assert.Null(page.ShortcutCommand(null, VaultMenuShortcut.Rename));
    }

    [Fact]
    public void SyncKeepsTheRowsThatStayAndTheirOrder()
    {
        object a = "a";
        object b = "b";
        object c = "c";
        object d = "d";
        List<object> rows = [a, b, c];

        VaultFolderList.Sync(rows, [a, d, c]);
        Assert.Equal([a, d, c], rows);

        VaultFolderList.Sync(rows, [c]);
        Assert.Equal([c], rows);

        VaultFolderList.Sync(rows, [b, c, a]);
        Assert.Equal([b, c, a], rows);
    }

    [Fact]
    public async Task DraggingAnItemOntoAFolderMovesItAsync()
    {
        await CreateAsync();
        await NewFolderAsync(string.Empty, "Work");
        await NewFolderAsync(string.Empty, "Shopping");
        await AddPasswordAsync("Northwind", "Work");
        VaultItemRowViewModel northwind = ItemRow("Northwind");

        // A folder row takes the drop, the empty space means the top, an item row takes none.
        Assert.Equal("Shopping", VaultViewModel.DropFolder(FolderRow("Shopping")));
        Assert.Equal(string.Empty, VaultViewModel.DropFolder(null));
        Assert.Null(VaultViewModel.DropFolder(northwind));

        Assert.False(page.CanDrop(northwind, "Work"));
        Assert.False(page.CanDrop(northwind, null));
        Assert.True(page.CanDrop(northwind, "Shopping"));
        Assert.True(page.CanDrop(northwind, string.Empty));
        Assert.Equal("Move to Shopping", page.DropCaption("Shopping"));
        Assert.Equal("Move to the top of the list", page.DropCaption(string.Empty));

        await page.DropAsync(northwind, "Shopping");
        Assert.Equal("Shopping", store.Session!.Entries.Single().Folder);

        // Dropping where it already is changes nothing.
        await page.DropAsync(ItemRow("Northwind"), "Shopping");
        Assert.Equal("Shopping", store.Session.Entries.Single().Folder);

        await page.DropAsync(ItemRow("Northwind"), string.Empty);
        Assert.Equal(string.Empty, store.Session.Entries.Single().Folder);
    }

    [Fact]
    public async Task DraggingAFolderNeverPutsItInsideItselfAsync()
    {
        await CreateAsync();
        await NewFolderAsync(string.Empty, "Work");
        await NewFolderAsync("Work", "Fabrikam");
        await NewFolderAsync(string.Empty, "Shopping");
        await AddPasswordAsync("Fabrikam CI", "Work/Fabrikam");
        VaultFolderRowViewModel work = FolderRow("Work");
        VaultFolderRowViewModel fabrikam = FolderRow("Work/Fabrikam");

        Assert.False(page.CanDrop(work, "Work"));
        Assert.False(page.CanDrop(work, "Work/Fabrikam"));
        Assert.False(page.CanDrop(work, string.Empty));
        Assert.False(page.CanDrop(fabrikam, "Work"));
        Assert.True(page.CanDrop(fabrikam, string.Empty));
        Assert.True(page.CanDrop(work, "Shopping"));

        await page.DropAsync(work, "Work/Fabrikam");
        Assert.Contains("Work/Fabrikam", store.Session!.Folders);

        await page.DropAsync(work, "Shopping");
        Assert.Equal(["Shopping", "Shopping/Work", "Shopping/Work/Fabrikam"], store.Session.Folders.Order(StringComparer.Ordinal));
        Assert.Equal("Shopping/Work/Fabrikam", store.Session.Entries.Single().Folder);

        // Nothing can be dropped while the vault is locked.
        VaultFolderRowViewModel moved = FolderRow("Shopping/Work");
        page.LockNowCommand.Execute(null);
        Assert.False(page.CanDrop(moved, string.Empty));
    }

    public void Dispose()
    {
        page.Dispose();
        store.Dispose();
        ((IDisposable)folder).Dispose();
    }
    #endregion

    #region Private Methods
    private async Task CreateAsync()
    {
        await page.LoadAsync();
        page.NewPassword = MasterPassword;
        page.ConfirmPassword = MasterPassword;
        await page.CreateCommand.ExecuteAsync(null);
        page.RecoveryKeySaved = true;
        await page.OpenNewVaultCommand.ExecuteAsync(null);
    }

    private async Task NewFolderAsync(string parent, string name)
    {
        page.PrepareNewFolder(parent);
        page.FolderName = name;
        Assert.True(await page.SaveFolderAsync(), page.FolderError);
    }

    private async Task AddPasswordAsync(string title, string folderPath, string username = "", string website = "")
    {
        page.AddItemCommand.Execute(VaultItemType.Password);
        page.Editor!.Title = title;
        page.Editor.Username = username;
        page.Editor.Website = website;
        page.Editor.Password = "Sample-" + "Pass-" + "4410";
        page.Editor.SetFolder(folderPath);
        await page.SaveEditorCommand.ExecuteAsync(null);
    }

    private VaultFolderRowViewModel FolderRow(string path)
    {
        return page.Rows.OfType<VaultFolderRowViewModel>().Single(row => row.Path == path);
    }

    private VaultItemRowViewModel ItemRow(string title)
    {
        return page.Rows.OfType<VaultItemRowViewModel>().Single(row => row.Title == title);
    }
    #endregion
}
