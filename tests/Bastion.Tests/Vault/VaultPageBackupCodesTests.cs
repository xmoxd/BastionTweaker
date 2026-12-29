using Bastion.Core.Services;
using Bastion.Presentation.Enums;
using Bastion.Presentation.Models;
using Bastion.Presentation.Services;
using Bastion.Presentation.ViewModels;
using Bastion.Tests.Doubles;
using Bastion.Tests.Fixtures;
using Bastion.Vault.Crypto;
using Bastion.Vault.Enums;
using Bastion.Vault.Model;
using Bastion.Vault.Services;
using Bastion.Windows.Personal;
using Bastion.Windows.Settings;
using Bastion.Windows.Subscriptions;
using Bastion.Windows.Unlock;
using Bastion.Windows.UserFiles;

namespace Bastion.Tests.Vault;

/// <summary>
/// Backup codes on the Vault page: adding them in the password form from pasted text or a
/// saved file, the Backup codes box in the item view, ticking a code as used, Copy next
/// code, the warning when few are left, and replacing the set. Codes can also be saved
/// without the form: from "Backup codes" in Add item, or from the open password.
/// </summary>
public sealed class VaultPageBackupCodesTests : IDisposable
{
    #region Constants
    private const string MasterPassword = "correct horse battery staple";
    private const string CodesFile = @"C:\Users\alex\Documents\github-recovery-codes.txt";
    #endregion

    #region Fields
    private readonly TemporaryFolder folder = new TemporaryFolder();
    private readonly FixedTimeProvider time = new FixedTimeProvider(new DateTimeOffset(2026, 12, 19, 12, 0, 0, TimeSpan.Zero)) { ManualTimers = true };
    private readonly MemoryVaultStorage storage = new MemoryVaultStorage();
    private readonly FakeClipboard clipboardAccess = new FakeClipboard();
    private readonly ScriptedFolderPicker picker = new ScriptedFolderPicker();
    private readonly VaultStore store;
    private readonly VaultViewModel page;
    #endregion

    public VaultPageBackupCodesTests()
    {
        CurrentUserRights rights = new CurrentUserRights();
        store = new VaultStore(storage, time, () => KdfParameters.Minimum);
        ProtectedPersonalJournal journal = new ProtectedPersonalJournal(rights, TestResets.SetAside(), folder.PathOf(@"Local\Bastion\History"));
        FixedAppDataFolder appData = new FixedAppDataFolder(folder.CreateFolder("ProgramData"));
        AutoScanManager autoScan = new AutoScanManager(new SettingsStore(appData, TestResets.SetAside()), new FakeAutoScanScheduler(), new FakeUnlockMachine(), new PendingDeleteStore(appData, TestResets.SetAside()));
        ReminderPublisher reminders = new ReminderPublisher(new ProtectedSubscriptionStore(rights, TestResets.SetAside(), folder.PathOf(@"Local\Bastion\Subscriptions")), storage, autoScan, new ResourceFileStrings(), time);
        page = new VaultViewModel(store, new VaultLock(store, new FakeHelloSigner()), new ClipboardClearer(clipboardAccess, time), new FakeVaultPlatform(), picker, new ScriptedDialogService(), new RecordingShellLauncher(), journal, new FakeScanSource(), reminders, new ResourceFileStrings(), time);
    }

    #region Public Methods
    [Fact]
    public async Task PastedCodesAreSavedWithThePasswordAsync()
    {
        await CreateAsync();
        StartPassword("GitHub");
        Assert.Equal("Add backup codes", page.Editor!.CodesButtonText);

        page.Editor.PrepareBackupCodes();
        Assert.Equal("Backup codes for GitHub", page.Editor.CodesDialogTitle);
        Assert.False(page.Editor.SaveBackupCodes());
        Assert.StartsWith("No codes were found.", page.Editor.CodesError);

        page.Editor.CodesText = "4f9k-2m7q  h3xp-81vd\nq7rt-55ke  m2zb-9wqa";
        Assert.Equal("4 codes found", page.Editor.CodesFoundText);
        Assert.True(page.Editor.SaveBackupCodes());
        Assert.Equal("Replace codes", page.Editor.CodesButtonText);
        await page.SaveEditorCommand.ExecuteAsync(null);

        VaultBackupCodesViewModel codes = page.Detail!.BackupCodes!;
        Assert.Equal("4 of 4 left", codes.LeftText);
        Assert.All(codes.Codes, code => Assert.Equal(VaultBackupCodeViewModel.Mask, code.DisplayText));
        codes.BeginReveal();
        Assert.Equal(["4f9k-2m7q", "h3xp-81vd", "q7rt-55ke", "m2zb-9wqa"], codes.Codes.Select(code => code.DisplayText));
        codes.EndReveal();
        Assert.Equal(VaultBackupCodeViewModel.Mask, codes.Codes[0].DisplayText);
    }

    [Fact]
    public async Task TickingACodeSavesItAndCopyNextSkipsItAsync()
    {
        await CreateWithCodesAsync("GitHub", "4f9k-2m7q\nh3xp-81vd\nq7rt-55ke");
        VaultBackupCodesViewModel codes = page.Detail!.BackupCodes!;

        codes.Codes[0].IsUsed = true;
        await codes.Codes[0].LastSave;

        Assert.Equal("2 of 3 left", codes.LeftText);
        Assert.False(codes.Codes[0].CanCopy);
        codes.CopyNextCommand.Execute(null);
        Assert.Equal("h3xp-81vd", clipboardAccess.Text);

        using VaultItem saved = store.Open(page.Detail.Item.Id);
        Assert.Equal(time.GetUtcNow(), VaultBackupCodes.Codes(saved)[0].UsedAt);
        Assert.Null(VaultBackupCodes.Codes(saved)[1].UsedAt);
    }

    [Fact]
    public async Task AWarningShowsWhenFewCodesAreLeftAsync()
    {
        await CreateWithCodesAsync("GitHub", "4f9k-2m7q\nh3xp-81vd\nq7rt-55ke\nm2zb-9wqa");
        VaultBackupCodesViewModel codes = page.Detail!.BackupCodes!;
        Assert.False(codes.IsLow);

        codes.Codes[0].IsUsed = true;
        codes.Codes[1].IsUsed = true;
        Assert.True(codes.IsLow);
        Assert.Equal("Only 2 left. Get new codes from GitHub, then use Replace codes.", codes.LowText);

        codes.Codes[2].IsUsed = true;
        codes.Codes[3].IsUsed = true;
        Assert.Equal("Every code is used. Get new codes from GitHub, then use Replace codes.", codes.LowText);
        await codes.Codes[3].LastSave;
    }

    [Fact]
    public async Task CodesReadFromAFileCanDeleteTheFileOnceSavedAsync()
    {
        await CreateAsync();
        storage.OutsideFiles[CodesFile] = System.Text.Encoding.UTF8.GetBytes("\uFEFFGitHub recovery codes\n4f9k-2m7q\nh3xp-81vd\n");
        picker.Files.Enqueue(CodesFile);
        StartPassword("GitHub");

        page.Editor!.PrepareBackupCodes();
        await page.Editor.OpenCodesFileCommand.ExecuteAsync(null);
        Assert.Equal("2 codes found in github-recovery-codes.txt", page.Editor.CodesFoundText);
        Assert.True(page.Editor.HasCodesFile);
        page.Editor.DeleteCodesFile = true;
        Assert.True(page.Editor.SaveBackupCodes());

        // Nothing is deleted until the item is saved.
        Assert.True(storage.OutsideFiles.ContainsKey(CodesFile));
        await page.SaveEditorCommand.ExecuteAsync(null);
        Assert.False(storage.OutsideFiles.ContainsKey(CodesFile));
        Assert.Equal("2 of 2 left", page.Detail!.BackupCodes!.LeftText);
    }

    [Fact]
    public async Task ReplacingTheCodesKeepsTheOldOnesUnderEarlierValuesAsync()
    {
        await CreateWithCodesAsync("GitHub", "4f9k-2m7q\nh3xp-81vd");

        page.EditSelectedCommand.Execute(null);
        Assert.Equal(("Replace codes", "2 backup codes are saved."), (page.Editor!.CodesButtonText, page.Editor.CodesSummary));
        page.Editor.PrepareBackupCodes();
        page.Editor.CodesText = "c8nd-4tfy\nx6ua-3hjp\np1ve-7rcm";
        Assert.True(page.Editor.SaveBackupCodes());
        await page.SaveEditorCommand.ExecuteAsync(null);

        Assert.Equal("3 of 3 left", page.Detail!.BackupCodes!.LeftText);
        VaultEarlierValueViewModel earlier = Assert.Single(page.Detail.Earlier);
        Assert.StartsWith("Backup codes replaced", earlier.WhenText);
        earlier.BeginReveal();
        Assert.Equal("4f9k-2m7q\nh3xp-81vd", earlier.DisplayText);
    }

    [Fact]
    public async Task EditingAPasswordLeavesItsCodesAloneAsync()
    {
        await CreateWithCodesAsync("GitHub", "4f9k-2m7q\nh3xp-81vd");
        page.Detail!.BackupCodes!.Codes[1].IsUsed = true;
        await page.Detail.BackupCodes.Codes[1].LastSave;

        page.EditSelectedCommand.Execute(null);
        Assert.Empty(page.Editor!.CustomFields);
        page.Editor.Username = "alex";
        await page.SaveEditorCommand.ExecuteAsync(null);

        Assert.Equal("1 of 2 left", page.Detail!.BackupCodes!.LeftText);
        Assert.DoesNotContain(page.Detail.Facts, fact => fact.Label.StartsWith("backupCode", StringComparison.Ordinal));
    }

    [Fact]
    public async Task ABackupCodesItemNeedsOnlyANameAndTheCodesAsync()
    {
        await CreateAsync();
        Assert.True(page.StartNewBackupCodes());
        Assert.True(page.Editor!.ShowsCodesName);
        Assert.Equal("Backup codes", page.Editor.CodesDialogTitle);

        page.Editor.CodesText = "4f9k-2m7q\rh3xp-81vd\r";
        Assert.Equal("2 codes found", page.Editor.CodesFoundText);
        Assert.False(page.Editor.SaveBackupCodes());
        Assert.Equal("Enter the account or site these codes are for.", page.Editor.CodesError);

        page.Editor.Title = "Contoso";
        Assert.True(page.Editor.SaveBackupCodes());
        await page.FinishBackupCodesAsync(true);

        Assert.Null(page.Editor);
        Assert.Equal(VaultPanel.Detail, page.Panel);
        Assert.Equal("Contoso", page.Detail!.Title);
        Assert.Equal("2 of 2 left", page.Detail.BackupCodes!.LeftText);
    }

    [Fact]
    public async Task CodesAddedFromTheOpenPasswordAreSavedAtOnceAsync()
    {
        await CreateAsync();
        StartPassword("GitHub");
        await page.SaveEditorCommand.ExecuteAsync(null);
        Assert.True(page.Detail!.CanHaveBackupCodes);
        Assert.Equal("Add backup codes", page.Detail.CodesButtonText);

        Assert.True(page.StartBackupCodes());
        Assert.False(page.Editor!.ShowsCodesName);
        Assert.Equal(VaultPanel.Detail, page.Panel);
        page.Editor.CodesText = "4f9k-2m7q\nh3xp-81vd\nq7rt-55ke";
        Assert.True(page.Editor.SaveBackupCodes());
        await page.FinishBackupCodesAsync(true);

        Assert.Null(page.Editor);
        Assert.Equal("3 of 3 left", page.Detail!.BackupCodes!.LeftText);
        Assert.Equal("Replace codes", page.Detail.CodesButtonText);
    }

    [Fact]
    public async Task CancellingTheCodesDialogSavesNothingAsync()
    {
        await CreateAsync();
        Assert.True(page.StartNewBackupCodes());
        page.Editor!.Title = "Contoso";
        page.Editor.CodesText = "4f9k-2m7q";

        await page.FinishBackupCodesAsync(false);

        Assert.Null(page.Editor);
        Assert.Null(page.Detail);
        Assert.Empty(store.Session!.Entries);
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

    private void StartPassword(string title)
    {
        page.AddItemCommand.Execute(VaultItemType.Password);
        page.Editor!.Title = title;
        page.Editor.Password = "Sample-" + "Pass-" + "2260";
    }

    private async Task CreateWithCodesAsync(string title, string codes)
    {
        await CreateAsync();
        StartPassword(title);
        page.Editor!.PrepareBackupCodes();
        page.Editor.CodesText = codes;
        Assert.True(page.Editor.SaveBackupCodes());
        await page.SaveEditorCommand.ExecuteAsync(null);
    }
    #endregion
}
