using Bastion.Core.Services;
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
/// folder, which moves what it holds up a level.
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
        page = new VaultViewModel(store, new VaultLock(store, new FakeHelloSigner()), new ClipboardClearer(new FakeClipboard(), time), new FakeVaultPlatform(), new ScriptedFolderPicker(), dialogs, journal, new FakeScanSource(), reminders, new ResourceFileStrings(), time);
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

    private async Task AddPasswordAsync(string title, string folderPath)
    {
        page.AddItemCommand.Execute(VaultItemType.Password);
        page.Editor!.Title = title;
        page.Editor.Password = "Sample-" + "Pass-" + "4410";
        page.Editor.SetFolder(folderPath);
        await page.SaveEditorCommand.ExecuteAsync(null);
    }
    #endregion
}
