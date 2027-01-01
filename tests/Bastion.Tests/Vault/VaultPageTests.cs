using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using System.Text;
using Bastion.Core.Enums;
using Bastion.Core.Services;
using Bastion.Presentation.Enums;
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
/// The Vault page as the user works it: first run with the recovery key, locking and
/// unlocking, the growing wait after a wrong password, the idle lock and Windows locking,
/// a password item saved, shown and copied, and the screen and crash dump guards. History
/// is checked to hold titles only.
/// </summary>
public sealed class VaultPageTests : IDisposable
{
    #region Constants
    private const string MasterPassword = "correct horse battery staple";
    #endregion

    #region Fields
    private readonly TemporaryFolder folder = new TemporaryFolder();
    private readonly FixedTimeProvider time = new FixedTimeProvider(new DateTimeOffset(2026, 12, 19, 12, 0, 0, TimeSpan.Zero)) { ManualTimers = true };
    private readonly MemoryVaultStorage storage = new MemoryVaultStorage();
    private readonly FakeVaultPlatform platform = new FakeVaultPlatform();
    private readonly FakeClipboard clipboardAccess = new FakeClipboard();
    private readonly ScriptedFolderPicker picker = new ScriptedFolderPicker();
    private readonly VaultStore store;
    private readonly ProtectedPersonalJournal journal;
    private readonly VaultViewModel page;
    private Exception? calibrateFailure;
    #endregion

    public VaultPageTests()
    {
        CurrentUserRights rights = new CurrentUserRights();
        store = new VaultStore(storage, time, Calibrate);
        journal = new ProtectedPersonalJournal(rights, TestResets.SetAside(), folder.PathOf(@"Local\Bastion\History"));
        FixedAppDataFolder appData = new FixedAppDataFolder(folder.CreateFolder("ProgramData"));
        AutoScanManager autoScan = new AutoScanManager(new SettingsStore(appData, TestResets.SetAside()), new FakeAutoScanScheduler(), new FakeUnlockMachine(), new PendingDeleteStore(appData, TestResets.SetAside()));
        ReminderPublisher reminders = new ReminderPublisher(new ProtectedSubscriptionStore(rights, TestResets.SetAside(), folder.PathOf(@"Local\Bastion\Subscriptions")), storage, autoScan, new ResourceFileStrings(), time);
        page = new VaultViewModel(store, new VaultLock(store, new FakeHelloSigner()), new ClipboardClearer(clipboardAccess, time), platform, picker, new ScriptedDialogService(), new RecordingShellLauncher(), journal, new FakeScanSource(), reminders, new ResourceFileStrings(), time);
    }

    #region Public Methods
    [Fact]
    public async Task FirstRunAsksForALongPasswordThenShowsTheRecoveryKeyOnceAsync()
    {
        await page.LoadAsync();
        Assert.Equal(VaultScreen.Create, page.Screen);

        page.NewPassword = "short";
        page.ConfirmPassword = "short";
        await page.CreateCommand.ExecuteAsync(null);
        Assert.Equal("Use at least 12 characters", page.CreateError);
        Assert.False(store.Exists());

        page.NewPassword = MasterPassword;
        page.ConfirmPassword = MasterPassword + "!";
        await page.CreateCommand.ExecuteAsync(null);
        Assert.Equal("The two passwords don't match.", page.CreateError);

        page.ConfirmPassword = MasterPassword;
        await page.CreateCommand.ExecuteAsync(null);
        Assert.Equal(VaultScreen.RecoveryKey, page.Screen);
        Assert.Equal(string.Empty, page.NewPassword);
        Assert.NotEmpty(page.RecoveryKeyText);
        Assert.True(platform.CrashDumpsExcluded);

        await page.OpenNewVaultCommand.ExecuteAsync(null);
        Assert.Equal(VaultScreen.RecoveryKey, page.Screen);

        page.RecoveryKeySaved = true;
        await page.OpenNewVaultCommand.ExecuteAsync(null);
        Assert.Equal(VaultScreen.Items, page.Screen);
        Assert.Equal(string.Empty, page.RecoveryKeyText);
        Assert.True(page.IsVaultEmpty);
    }

    [Fact]
    public async Task AddingTheFirstItemShowsTheEditorInPlaceOfTheEmptyVaultAsync()
    {
        await CreateAsync();
        Assert.True(page.IsVaultEmpty);
        Assert.True(page.IsEmptyStateShown);

        page.AddItemCommand.Execute(VaultItemType.Password);
        Assert.True(page.IsEditorPanel);
        Assert.False(page.IsEmptyStateShown);

        page.CancelEditorCommand.Execute(null);
        Assert.True(page.IsEmptyStateShown);
    }

    [Fact]
    public async Task AfterUnlockingTheFirstItemIsOpenAndNoRowStaysSelectedWithoutItAsync()
    {
        await CreateAsync();
        page.AddItemCommand.Execute(VaultItemType.Password);
        page.Editor!.Title = "GitHub";
        page.Editor.Password = "Sample-" + "Pass-" + "5521";
        await page.SaveEditorCommand.ExecuteAsync(null);

        page.LockNowCommand.Execute(null);
        Assert.Null(page.SelectedRow);

        await UnlockAsync();
        Assert.True(page.IsDetailPanel);
        Assert.Same(page.Items[0], page.SelectedRow);
        Assert.Equal("GitHub", page.Detail!.Title);
    }

    [Fact]
    public async Task InANarrowWindowTheListAndTheOpenItemTakeTurnsAsync()
    {
        await CreateAsync();
        page.AddItemCommand.Execute(VaultItemType.Password);
        page.Editor!.Title = "GitHub";
        page.Editor.Password = "Sample-" + "Pass-" + "4410";
        await page.SaveEditorCommand.ExecuteAsync(null);
        page.LockNowCommand.Execute(null);
        await UnlockAsync();
        Assert.True(page.IsDetailPanel);
        Assert.Equal((true, true, false), (page.IsListShown, page.IsPaneShown, page.IsBackShown));

        // The item the vault opened by itself gives way to the list.
        page.IsNarrow = true;
        Assert.Equal((true, false, false), (page.IsListShown, page.IsPaneShown, page.IsBackShown));

        // One the person opens takes the width, and stays open if the window narrows again.
        page.SelectedRow = page.Items[0];
        Assert.Equal((false, true, true), (page.IsListShown, page.IsPaneShown, page.IsBackShown));
        page.IsNarrow = false;
        page.IsNarrow = true;
        Assert.True(page.IsDetailPanel);

        page.BackToListCommand.Execute(null);
        Assert.Equal((true, false, false), (page.IsListShown, page.IsPaneShown, page.IsBackShown));
        Assert.Null(page.Detail);

        page.AddItemCommand.Execute(VaultItemType.SecureNote);
        Assert.Equal((false, true, false), (page.IsListShown, page.IsPaneShown, page.IsBackShown));
    }

    [Fact]
    public async Task AMissingCryptographyLibraryShowsAMessageInsteadOfClosingBastionAsync()
    {
        const string Missing = "The vault can't start because a file it needs for encryption is missing. Reinstall Bastion Tweaker, then try again.";
        await page.LoadAsync();
        page.NewPassword = MasterPassword;
        page.ConfirmPassword = MasterPassword;
        calibrateFailure = new PlatformNotSupportedException("libsodium could not be loaded.");
        await page.CreateCommand.ExecuteAsync(null);
        Assert.Equal(Missing, page.CreateError);
        Assert.Equal(VaultScreen.Create, page.Screen);
        Assert.False(page.IsWorking);
        Assert.False(store.Exists());

        calibrateFailure = null;
        await page.CreateCommand.ExecuteAsync(null);
        string recoveryKey = page.RecoveryKeyText;
        page.RecoveryKeySaved = true;
        await page.OpenNewVaultCommand.ExecuteAsync(null);
        page.LockNowCommand.Execute(null);

        storage.ReadFailure = new PlatformNotSupportedException("libsodium could not be loaded.");
        page.UnlockPassword = MasterPassword;
        await page.UnlockCommand.ExecuteAsync(null);
        Assert.Equal(Missing, page.UnlockError);
        Assert.Equal(VaultScreen.Locked, page.Screen);
        Assert.Equal(string.Empty, page.UnlockPassword);
        Assert.False(page.IsWorking);

        page.ShowRecoveryUnlockCommand.Execute(null);
        page.RecoveryInput = recoveryKey;
        await page.UnlockWithRecoveryKeyCommand.ExecuteAsync(null);
        Assert.Equal(Missing, page.RecoveryError);
        Assert.Equal(VaultScreen.RecoveryUnlock, page.Screen);
        Assert.False(store.IsUnlocked);
    }

    [Fact]
    public async Task AOneSecondWaitIsWrittenInTheSingularAsync()
    {
        await CreateAsync();
        page.LockNowCommand.Execute(null);

        page.UnlockPassword = "not the password at all";
        await page.UnlockCommand.ExecuteAsync(null);
        Assert.Equal("That password isn't right. You can try again in 1 second.", page.UnlockError);

        time.Advance(TimeSpan.FromSeconds(2));
        page.Tick();
        page.UnlockPassword = "still not the password";
        await page.UnlockCommand.ExecuteAsync(null);
        Assert.Equal("That password isn't right. You can try again in 2 seconds.", page.UnlockError);
    }

    [Fact]
    public async Task AWrongPasswordMakesTheNextTryWaitAndTheRightOneOpensTheVaultAsync()
    {
        await CreateAsync();
        page.LockNowCommand.Execute(null);
        Assert.Equal(VaultScreen.Locked, page.Screen);
        Assert.False(store.IsUnlocked);
        Assert.False(platform.CrashDumpsExcluded);

        page.UnlockPassword = "not the password at all";
        await page.UnlockCommand.ExecuteAsync(null);
        Assert.StartsWith("That password isn't right. You can try again in ", page.UnlockError, StringComparison.Ordinal);
        Assert.True(page.IsWaiting);
        Assert.Equal(string.Empty, page.UnlockPassword);

        page.UnlockPassword = MasterPassword;
        await page.UnlockCommand.ExecuteAsync(null);
        Assert.Equal(VaultScreen.Locked, page.Screen);

        time.Advance(TimeSpan.FromMinutes(1));
        page.Tick();
        Assert.False(page.IsWaiting);
        Assert.Equal("That password isn't right.", page.UnlockError);
        await page.UnlockCommand.ExecuteAsync(null);
        Assert.Equal(VaultScreen.Items, page.Screen);
        Assert.True(store.IsUnlocked);
    }

    [Fact]
    public async Task TheVaultLocksWhenIdleAndWhenWindowsLocksUnlessThatIsTurnedOffAsync()
    {
        await CreateAsync();
        platform.Idle = TimeSpan.FromMinutes(4);
        page.Tick();
        Assert.True(store.IsUnlocked);

        platform.Idle = TimeSpan.FromMinutes(5);
        page.Tick();
        Assert.Equal(VaultScreen.Locked, page.Screen);
        Assert.False(store.IsUnlocked);

        await UnlockAsync();
        platform.Idle = TimeSpan.Zero;
        page.LockFor(VaultLockReason.WindowsLocked);
        Assert.False(store.IsUnlocked);

        await UnlockAsync();
        await page.OpenSettingsCommand.ExecuteAsync(null);
        page.Settings.LockWithWindows = false;
        page.BackToVaultCommand.Execute(null);
        page.LockFor(VaultLockReason.WindowsLocked);
        Assert.True(store.IsUnlocked);
        page.LockFor(VaultLockReason.Idle);
        Assert.False(store.IsUnlocked);
    }

    [Fact]
    public async Task APasswordIsSavedMaskedCopiedPrivatelyAndRecordedByTitleOnlyAsync()
    {
        await CreateAsync();
        string secret = "Sample-" + "Pass-" + "7731";
        page.AddItemCommand.Execute(VaultItemType.Password);
        VaultEditorViewModel editor = page.Editor!;
        editor.Title = "GitHub";
        editor.Username = "sample.user";
        editor.Password = secret;
        await page.SaveEditorCommand.ExecuteAsync(null);

        Assert.Equal(VaultPanel.Detail, page.Panel);
        Assert.Equal("GitHub", Assert.Single(page.Items).Title);
        VaultFieldViewModel field = page.Detail!.Fields.Single(item => item.IsSecret);
        Assert.DoesNotContain(secret, field.DisplayText, StringComparison.Ordinal);

        field.CopyCommand.Execute(null);
        Assert.Equal((secret, true), (clipboardAccess.Text, clipboardAccess.MarkedPrivate));
        Assert.Equal(("Copied. Clears in 30 seconds.", true), (page.CopiedText, page.IsCopiedOpen));

        page.LockNowCommand.Execute(null);
        Assert.Null(clipboardAccess.Text);
        Assert.Equal([(PersonalAction.Created, "GitHub"), (PersonalAction.Copied, "GitHub")], journal.ReadAll().OrderBy(change => change.At).ThenBy(change => change.Action).Select(change => (change.Action, change.Subject)));
        Assert.DoesNotContain(journal.ReadAll(), change => change.Subject.Contains(secret, StringComparison.Ordinal));
    }

    [Fact]
    public async Task ASecureNoteIsMaskedAndKeepsItsEarlierTextWhenEditedAsync()
    {
        await CreateAsync();
        string first = "Sample-" + "Wifi-" + "One";
        page.AddItemCommand.Execute(VaultItemType.SecureNote);
        page.Editor!.Title = "Home Wi-Fi";
        page.Editor.Note = first;
        await page.SaveEditorCommand.ExecuteAsync(null);

        time.Advance(TimeSpan.FromDays(3));
        page.EditSelectedCommand.Execute(null);
        Assert.Equal(first, page.Editor!.Note);
        page.Editor.Note = "Sample-" + "Wifi-" + "Two";
        await page.SaveEditorCommand.ExecuteAsync(null);

        VaultItemDetailViewModel detail = page.Detail!;
        Assert.Equal(0, detail.Item.Notes.Length);
        Assert.False(detail.HasNotes);
        VaultFieldViewModel note = Assert.Single(detail.Fields, field => field.IsMultiline);
        Assert.True(note.IsSecret);
        Assert.Equal(VaultFieldViewModel.Mask, note.DisplayText);
        VaultEarlierValueViewModel earlier = Assert.Single(detail.Earlier);
        Assert.Equal(VaultFieldViewModel.Mask, earlier.DisplayText);
        Assert.Contains(detail.Facts, fact => fact.Label == "Created");
    }

    [Fact]
    public async Task ANewCertificateChosenFromAFileIsSavedWithItsDetailsAsync()
    {
        await CreateAsync();
        string path = @"C:\Users\alex\Documents\signing.pem";
        using (RSA key = RSA.Create(2048))
        {
            CertificateRequest request = new CertificateRequest("CN=Sample Signing", key, HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1);
            using X509Certificate2 certificate = request.CreateSelfSigned(new DateTimeOffset(2026, 1, 1, 0, 0, 0, TimeSpan.Zero), new DateTimeOffset(2027, 6, 30, 0, 0, 0, TimeSpan.Zero));
            storage.OutsideFiles[path] = Encoding.ASCII.GetBytes(certificate.ExportCertificatePem());
        }

        page.AddItemCommand.Execute(VaultItemType.Certificate);
        picker.Files.Enqueue(path);
        await page.Editor!.ChooseFileCommand.ExecuteAsync(null);
        page.Editor.Title = "Signing";
        await page.SaveEditorCommand.ExecuteAsync(null);

        Assert.Null(page.Editor);
        Assert.Equal(VaultPanel.Detail, page.Panel);
        Assert.Equal("Signing", Assert.Single(page.Items).Title);
        Assert.True(page.Detail!.IsCertificate);
        Assert.Equal(("Subject", "CN=Sample Signing"), (page.Detail.Facts[0].Label, page.Detail.Facts[0].DisplayText));
        Assert.Equal("30 Jun 2027", page.Detail.Facts.Single(fact => fact.Label == "Expires").DisplayText);
    }

    [Fact]
    public async Task ATokenCanNeverExpireOrExpireAfterAChosenTimeAsync()
    {
        await CreateAsync();
        page.AddItemCommand.Execute(VaultItemType.AccessToken);
        VaultEditorViewModel editor = page.Editor!;
        Assert.Equal(["In 7 days", "In 30 days", "In 60 days", "In 90 days", "In 1 year", "On a date", "Never"], editor.ExpiryChoices);
        Assert.Equal((6, "This token never expires, so Bastion does not remind you."), (editor.ExpiryIndex, editor.ExpiryHint));

        editor.ExpiryIndex = 1;
        Assert.Equal(new DateTime(2027, 1, 18), editor.ExpiresDate!.Value.Date);
        Assert.Equal("Expires on 18 Jan 2027. Bastion reminds you 30, 7 and 1 days before.", editor.ExpiryHint);
        editor.ExpiresDate = new DateTimeOffset(2027, 2, 3, 0, 0, 0, TimeSpan.Zero);
        Assert.Equal((5, true), (editor.ExpiryIndex, editor.IsExpiryOnDate));
        editor.ExpiryIndex = 6;
        Assert.Null(editor.ExpiresDate);

        editor.Title = "Deploy token";
        editor.Service = "GitHub";
        editor.Token = "Sample-" + "Token-" + "7719";
        await page.SaveEditorCommand.ExecuteAsync(null);
        Assert.Equal("Never", page.Detail!.Facts.Single(fact => fact.Label == "Expires").DisplayText);

        page.EditSelectedCommand.Execute(null);
        Assert.Equal(6, page.Editor!.ExpiryIndex);
        page.Editor.ExpiryIndex = 0;
        await page.SaveEditorCommand.ExecuteAsync(null);
        Assert.Equal("26 Dec 2026", page.Detail!.Facts.Single(fact => fact.Label == "Expires").DisplayText);
    }

    [Fact]
    public async Task AnExpiredCertificateShowsTheDateItExpiredAndItsDetailsInPairsAsync()
    {
        store.Create(MasterPassword);
        using (VaultItem item = new VaultItem { Id = Guid.NewGuid(), Type = VaultItemType.Certificate, Title = "Build signing certificate", ExpiresAt = new DateTimeOffset(2026, 12, 16, 12, 0, 0, TimeSpan.Zero) })
        {
            item.SetField(VaultFieldNames.Subject, VaultFieldKind.Text, SecretText.FromString("CN=Sample Build"), time.GetUtcNow());
            item.SetField(VaultFieldNames.Issuer, VaultFieldKind.Text, SecretText.FromString("CN=Sample Issuer"), time.GetUtcNow());
            item.SetField(VaultFieldNames.ValidFrom, VaultFieldKind.Text, SecretText.FromString("2024-12-16"), time.GetUtcNow());
            item.SetField(VaultFieldNames.Thumbprint, VaultFieldKind.Text, SecretText.FromString("0011223344556677889900AABBCCDDEEFF001122"), time.GetUtcNow());
            store.Save(item);
        }

        store.Lock();
        await page.LoadAsync();
        await UnlockAsync();

        VaultItemDetailViewModel detail = page.Detail!;
        Assert.Equal("Build signing certificate", detail.Title);
        Assert.True(detail.IsCertificate);
        Assert.Equal("Expired 16 Dec 2026", detail.HeaderBadgeText);
        Assert.Equal(["Subject", "Issuer", "Valid from", "Expires"], detail.Facts.Select(fact => fact.Label));
        Assert.Equal("16 Dec 2024", detail.Facts[2].DisplayText);
        Assert.Equal([("Subject", "Issuer"), ("Valid from", "Expires")], detail.FactRows.Select(row => (row.Left.Label, row.Right?.Label)));
        Assert.True(detail.FactRows.All(row => row.HasRight));
        Assert.Contains(detail.LowerFields, field => field.Label == "Thumbprint");
    }

    [Fact]
    public async Task ThePageIsKeptOutOfScreenCaptureWhileItIsShownAsync()
    {
        await CreateAsync();
        page.SetVisible(true);
        Assert.True(platform.CaptureExcluded);

        page.SetVisible(false);
        Assert.False(platform.CaptureExcluded);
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

    private KdfParameters Calibrate()
    {
        if (calibrateFailure != null)
            throw calibrateFailure;

        return KdfParameters.Minimum;
    }

    private async Task UnlockAsync()
    {
        page.UnlockPassword = MasterPassword;
        await page.UnlockCommand.ExecuteAsync(null);
        Assert.True(store.IsUnlocked);
    }
    #endregion
}
