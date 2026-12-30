using Bastion.Core.Enums;
using Bastion.Core.Models;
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

namespace Bastion.Tests.Home;

/// <summary>
/// Home's "Due soon" and "Expiring soon" cards: subscriptions due within a week with free
/// trials marked, vault items by title while the vault is open and only as a count once it
/// is locked, and the links to both pages.
/// </summary>
public sealed class PersonalSummaryTests : IDisposable
{
    #region Constants
    private const string MasterPassword = "correct horse battery staple";
    #endregion

    #region Fields
    private readonly TemporaryFolder folder = new TemporaryFolder();
    private readonly FixedTimeProvider time = new FixedTimeProvider(new DateTimeOffset(2026, 12, 19, 12, 0, 0, TimeSpan.Zero)) { ManualTimers = true };
    private readonly MemoryVaultStorage vaultStorage = new MemoryVaultStorage();
    private readonly RecordingNavigationService navigation = new RecordingNavigationService();
    private readonly ProtectedSubscriptionStore subscriptionStore;
    private readonly VaultStore vaultStore;
    private readonly SubscriptionsViewModel subscriptions;
    private readonly VaultViewModel vault;
    private readonly PersonalSummaryViewModel summary;
    #endregion

    public PersonalSummaryTests()
    {
        CurrentUserRights rights = new CurrentUserRights();
        subscriptionStore = new ProtectedSubscriptionStore(rights, TestResets.SetAside(), folder.PathOf(@"Local\Bastion\Subscriptions"));
        ProtectedPersonalJournal journal = new ProtectedPersonalJournal(rights, TestResets.SetAside(), folder.PathOf(@"Local\Bastion\History"));
        FixedAppDataFolder appData = new FixedAppDataFolder(folder.CreateFolder("ProgramData"));
        AutoScanManager autoScan = new AutoScanManager(new SettingsStore(appData, TestResets.SetAside()), new FakeAutoScanScheduler(), new FakeUnlockMachine(), new PendingDeleteStore(appData, TestResets.SetAside()));
        ReminderPublisher reminders = new ReminderPublisher(subscriptionStore, vaultStorage, autoScan, new ResourceFileStrings(), time);
        vaultStore = new VaultStore(vaultStorage, time, () => KdfParameters.Minimum);
        subscriptions = new SubscriptionsViewModel(subscriptionStore, reminders, journal, new RecordingShellLauncher(), new ScriptedFolderPicker(), new MemoryTextClipboard(), new ScriptedDialogService(), vaultStore, new FixedHomeRegion(), new ResourceFileStrings(), time);
        vault = new VaultViewModel(vaultStore, new VaultLock(vaultStore, new FakeHelloSigner()), new ClipboardClearer(new FakeClipboard(), time), new FakeVaultPlatform(), new ScriptedFolderPicker(), new ScriptedDialogService(), new RecordingShellLauncher(), journal, new FakeScanSource(), reminders, new ResourceFileStrings(), time);
        summary = new PersonalSummaryViewModel(subscriptions, vault, navigation, new ResourceFileStrings(), time);
    }

    #region Public Methods
    [Fact]
    public async Task NothingDueAndNoVaultHidesBothCardsAsync()
    {
        await subscriptions.LoadAsync();
        await vault.LoadAsync();
        await summary.RefreshAsync();

        Assert.False(summary.HasDueSoon);
        Assert.False(summary.HasExpiring);
        Assert.False(summary.HasAnyCard);
    }

    [Fact]
    public async Task SubscriptionsDueWithinAWeekAreListedAndATrialIsMarkedAsync()
    {
        subscriptionStore.Save(new SubscriptionBook
        {
            Subscriptions =
            [
                new Subscription { Id = Guid.NewGuid(), Name = "Contoso Stream", Amount = 12.99m, Currency = "USD", NextDue = new DateOnly(2026, 12, 21), AnchorDay = 21 },
                new Subscription { Id = Guid.NewGuid(), Name = "Fabrikam Fitness", Amount = 24.00m, Currency = "EUR", NextDue = new DateOnly(2026, 12, 24), AnchorDay = 24, Status = SubscriptionStatus.FreeTrial, TrialEndsOn = new DateOnly(2026, 12, 24) },
                new Subscription { Id = Guid.NewGuid(), Name = "Litware VPN", Amount = 4.99m, Currency = "USD", NextDue = new DateOnly(2027, 1, 15), AnchorDay = 15 }
            ]
        });
        await subscriptions.LoadAsync();
        await summary.RefreshAsync();

        Assert.True(summary.HasDueSoon);
        Assert.True(summary.HasAnyCard);
        Assert.Equal([("Contoso Stream · 12.99 USD", "in 2 days", ReminderTone.Plain), ("Fabrikam Fitness trial ends", "in 5 days", ReminderTone.Caution)], summary.DueSoon.Select(row => (row.Title, row.When, row.Tone)));
        Assert.True(summary.DueSoon[1].IsCaution);
        Assert.False(summary.DueSoon[1].IsPlain);

        summary.OpenSubscriptionsCommand.Execute(null);
        Assert.Equal(AppPage.Subscriptions, navigation.CurrentPage);
    }

    [Fact]
    public async Task ExpiringItemsShowTitlesWhileOpenAndOnlyACountOnceLockedAsync()
    {
        vaultStore.Create(MasterPassword);
        SaveExpiring("Fabrikam CI deploy token", time.GetUtcNow().AddDays(6));
        SaveExpiring("Build signing certificate", time.GetUtcNow().AddDays(-3));
        SaveExpiring("Contoso API key", time.GetUtcNow().AddDays(90));
        vaultStore.Lock();

        await vault.LoadAsync();
        vault.UnlockPassword = MasterPassword;
        await vault.UnlockCommand.ExecuteAsync(null);
        await summary.RefreshAsync();

        Assert.True(summary.HasExpiring);
        Assert.False(summary.HasLockedExpiring);
        Assert.Equal([("Build signing certificate", "expired", ReminderTone.Critical), ("Fabrikam CI deploy token", "in 6 days", ReminderTone.Caution)], summary.ExpiringSoon.Select(row => (row.Title, row.When, row.Tone)));

        vault.LockNowCommand.Execute(null);
        await summary.RefreshAsync();

        Assert.True(summary.HasExpiring);
        Assert.Empty(summary.ExpiringSoon);
        Assert.True(summary.HasLockedExpiring);
        Assert.Equal("2 vault items expire soon. Open the vault to see which.", summary.LockedExpiringText);
        Assert.DoesNotContain("Fabrikam", summary.LockedExpiringText, StringComparison.Ordinal);

        summary.OpenVaultCommand.Execute(null);
        Assert.Equal(AppPage.Vault, navigation.CurrentPage);
    }

    public void Dispose()
    {
        vault.Dispose();
        vaultStore.Dispose();
        ((IDisposable)folder).Dispose();
    }
    #endregion

    #region Private Methods
    private void SaveExpiring(string title, DateTimeOffset expiresAt)
    {
        using VaultItem item = new VaultItem { Id = Guid.NewGuid(), Type = VaultItemType.AccessToken, Title = title, ExpiresAt = expiresAt };
        item.SetField(VaultFieldNames.Token, VaultFieldKind.Secret, SecretText.FromString("sample-" + "value"), time.GetUtcNow());
        vaultStore.Save(item);
    }
    #endregion
}
