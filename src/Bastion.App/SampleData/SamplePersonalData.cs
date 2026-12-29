using System.Text;
using Bastion.Core.Enums;
using Bastion.Core.Interfaces;
using Bastion.Core.Models;
using Bastion.Vault.Crypto;
using Bastion.Vault.Enums;
using Bastion.Vault.Interfaces;
using Bastion.Vault.Model;
using Bastion.Vault.Services;
using Bastion.Windows.Personal;
using Bastion.Windows.Secrets;
using Bastion.Windows.Subscriptions;
using Bastion.Windows.UserFiles;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace Bastion.App.SampleData;

/// <summary>
/// The Vault and Subscriptions pages in sample data mode. The vault, the subscriptions and
/// the personal history live in the sample session's own folder, which is removed when the
/// window closes. The vault uses the smallest key-derivation settings so it opens at once,
/// Windows Hello is never offered, and the exposed-secrets scan reads fictional files.
///
/// The vault starts open with alex's items. --sample-vault=new starts at the first-run
/// screen instead, and --sample-vault=locked starts locked (the sample master password is
/// <see cref="MasterPassword"/>).
/// </summary>
public static class SamplePersonalData
{
    #region Constants
    public const string MasterPassword = "sample master password";
    private const string VaultArgument = "--sample-vault=";
    private const string NewVault = "new";
    private const string LockedVault = "locked";
    private const string WorkFolder = "Work";
    private const string FabrikamFolder = "Work/Fabrikam";
    #endregion

    #region Public Methods
    public static void Use(IServiceCollection services, SampleDataFolder folder)
    {
        string vaultFolder = folder.GetFolder("Vault");
        string personalFolder = folder.GetFolder("Personal");

        services.RemoveAll<IVaultStorage>();
        services.AddSingleton<IVaultStorage>(provider => new WindowsVaultStorage(provider.GetRequiredService<IDesktopUserRights>(), vaultFolder));
        services.RemoveAll<ISubscriptionStore>();
        services.AddSingleton<ISubscriptionStore>(provider => new ProtectedSubscriptionStore(provider.GetRequiredService<IDesktopUserRights>(), provider.GetRequiredService<IDataResetLog>(), personalFolder));
        services.RemoveAll<IPersonalJournal>();
        services.AddSingleton<IPersonalJournal>(provider => new ProtectedPersonalJournal(provider.GetRequiredService<IDesktopUserRights>(), provider.GetRequiredService<IDataResetLog>(), personalFolder));
        services.AddSingleton<SampleScanSource>();
        services.RemoveAll<IScanFileSource>();
        services.AddSingleton<IScanFileSource>(provider => provider.GetRequiredService<SampleScanSource>());
        services.RemoveAll<IHelloSigner>();
        services.AddSingleton<IHelloSigner, SampleHelloSigner>();
        services.RemoveAll<VaultStore>();
        services.AddSingleton(provider => new VaultStore(provider.GetRequiredService<IVaultStorage>(), provider.GetRequiredService<TimeProvider>(), () => KdfParameters.Minimum));
    }

    /// <summary>
    /// Fills the sample vault and the subscriptions with the names the Figma frames use.
    /// </summary>
    public static async Task SeedAsync(IServiceProvider services, IReadOnlyList<string> arguments, CancellationToken cancellationToken)
    {
        DateTimeOffset now = services.GetRequiredService<TimeProvider>().GetUtcNow();
        services.GetRequiredService<ISubscriptionStore>().Save(SampleBook(DateOnly.FromDateTime(now.LocalDateTime)));

        string vaultState = arguments.Where(argument => argument.StartsWith(VaultArgument, StringComparison.OrdinalIgnoreCase)).Select(argument => argument[VaultArgument.Length..]).FirstOrDefault() ?? string.Empty;

        if (string.Equals(vaultState, NewVault, StringComparison.OrdinalIgnoreCase))
            return;

        VaultStore store = services.GetRequiredService<VaultStore>();
        store.Create(MasterPassword);
        await AddItemsAsync(store, now, cancellationToken);

        if (string.Equals(vaultState, LockedVault, StringComparison.OrdinalIgnoreCase))
            store.Lock();
    }
    #endregion

    #region Private Methods
    private static async Task AddItemsAsync(VaultStore store, DateTimeOffset now, CancellationToken cancellationToken)
    {
        // Figma: Vault - Folders in the list.
        store.CreateFolder(string.Empty, "Shopping");
        store.CreateFolder(string.Empty, "Social media");

        using (VaultItem github = NewItem(VaultItemType.Password, "GitHub", now.AddDays(-200), true, "work", "code"))
        {
            Set(github, VaultFieldNames.Username, VaultFieldKind.Text, "alex@contoso.com", now);
            Set(github, VaultFieldNames.Password, VaultFieldKind.Secret, "sample-Old-Password-1", now.AddDays(-200));
            Set(github, VaultFieldNames.Password, VaultFieldKind.Secret, "sample-Orbit-Lantern-42", now.AddDays(-46));
            Set(github, VaultFieldNames.Website, VaultFieldKind.Url, "github.com", now);
            Set(github, "Recovery email", VaultFieldKind.Text, "alex.recovery@contoso.com", now);
            Set(github, "Security question", VaultFieldKind.Secret, "sample answer", now);
            github.Notes = SecretText.FromString("Two-factor codes are in the authenticator app on my phone.");
            using MemoryStream codes = new MemoryStream(Encoding.UTF8.GetBytes(new string('x', 900)), false);
            github.Attachments.Add(await store.AddAttachmentAsync(codes, "github-recovery-codes.txt", cancellationToken));
            // Figma: Vault - Password item, backup codes. Two of the ten are used.
            VaultBackupCodes.Replace(github, ["4f9k-2m7q", "h3xp-81vd", "q7rt-55ke", "m2zb-9wqa", "c8nd-4tfy", "x6ua-3hjp", "p1ve-7rcm", "w5ks-0gdn", "b9yq-6lzt", "t4ho-2xme"], now.AddDays(-46));
            github.Fields.First(field => field.Kind == VaultFieldKind.BackupCode).UsedAt = now.AddDays(-30);
            github.Fields.Where(field => field.Kind == VaultFieldKind.BackupCode).Skip(1).First().UsedAt = now.AddDays(-9);
            github.UpdatedAt = now.AddDays(-46);
            github.Folder = WorkFolder;
            store.Save(github);
        }

        using (VaultItem token = NewItem(VaultItemType.AccessToken, "Fabrikam CI deploy token", now.AddDays(-85), false, "ci"))
        {
            Set(token, VaultFieldNames.Service, VaultFieldKind.Text, "Fabrikam DevOps", now);
            Set(token, VaultFieldNames.Token, VaultFieldKind.Secret, "fab_" + new string('0', 32), now.AddDays(-150));
            Set(token, VaultFieldNames.Token, VaultFieldKind.Secret, "fab_" + new string('1', 32), now.AddDays(-85));
            Set(token, VaultFieldNames.Scopes, VaultFieldKind.Text, "build:read, release:write", now);
            Set(token, VaultFieldNames.Created, VaultFieldKind.Date, now.AddDays(-85).ToString("yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture), now);
            token.ExpiresAt = now.AddDays(6);
            token.Notes = SecretText.FromString("Used by the nightly release pipeline. Create a new one in the Fabrikam DevOps portal before this one expires.");
            token.Folder = FabrikamFolder;
            store.Save(token);
        }

        using (VaultItem certificate = NewItem(VaultItemType.Certificate, "Build signing certificate", now.AddDays(-300), false))
        {
            Set(certificate, VaultFieldNames.Subject, VaultFieldKind.Text, "CN=Contoso Build Signing, O=Contoso Ltd", now);
            Set(certificate, VaultFieldNames.Issuer, VaultFieldKind.Text, "CN=Contoso Internal CA", now);
            Set(certificate, VaultFieldNames.Thumbprint, VaultFieldKind.Text, "3F2A9C4177D0B85E1A6C04F9D2E36B1890AA5C7E", now);
            Set(certificate, VaultFieldNames.ValidFrom, VaultFieldKind.Date, now.AddDays(-739).ToString("yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture), now);
            Set(certificate, VaultFieldNames.Passphrase, VaultFieldKind.Secret, "sample-file-password", now);
            certificate.ExpiresAt = now.AddDays(-9);
            using MemoryStream file = new MemoryStream(Encoding.UTF8.GetBytes("sample certificate"), false);
            certificate.Attachments.Add(await store.AddAttachmentAsync(file, "build-signing.pfx", cancellationToken));
            certificate.Folder = FabrikamFolder;
            store.Save(certificate);
        }

        using (VaultItem vpn = NewItem(VaultItemType.Password, "Contoso VPN", now.AddDays(-120), false))
        {
            Set(vpn, VaultFieldNames.Username, VaultFieldKind.Text, "alex.k", now);
            Set(vpn, VaultFieldNames.Password, VaultFieldKind.Secret, "sample-Harbor-Maple-7", now);
            store.Save(vpn);
        }

        using (VaultItem wifi = NewItem(VaultItemType.SecureNote, "Wi-Fi at home", now.AddDays(-293), true, "home"))
        {
            Set(wifi, VaultFieldNames.Note, VaultFieldKind.Multiline, "Network: Fabrikam-Home\nPassword: sample-wifi-first", now.AddDays(-293));
            Set(wifi, VaultFieldNames.Note, VaultFieldKind.Multiline, "Network: Fabrikam-Home\nPassword: sample-wifi-second", now.AddDays(-201));
            Set(wifi, VaultFieldNames.Note, VaultFieldKind.Multiline, "Network: Fabrikam-Home\nPassword: sample-wifi-password", now.AddDays(-67));
            store.Save(wifi);
        }

        using (VaultItem apiKey = NewItem(VaultItemType.AccessToken, "Northwind API key", now.AddDays(-60), false))
        {
            Set(apiKey, VaultFieldNames.Service, VaultFieldKind.Text, "Northwind", now);
            Set(apiKey, VaultFieldNames.Token, VaultFieldKind.Secret, "nw_" + new string('2', 32), now);
            apiKey.ExpiresAt = now.AddDays(24);
            apiKey.Folder = WorkFolder;
            store.Save(apiKey);
        }

        using (VaultItem backup = NewItem(VaultItemType.File, "Router backup", now.AddDays(-30), false))
        {
            using MemoryStream file = new MemoryStream(new byte[2048], false);
            backup.Attachments.Add(await store.AddAttachmentAsync(file, "router-config.bin", cancellationToken));
            store.Save(backup);
        }

        using (VaultItem sshKey = NewItem(VaultItemType.Certificate, "Build server SSH key", now.AddDays(-500), false))
        {
            using MemoryStream file = new MemoryStream(Encoding.UTF8.GetBytes("sample key"), false);
            sshKey.Attachments.Add(await store.AddAttachmentAsync(file, "id_build", cancellationToken));
            store.Save(sshKey);
        }
    }

    private static VaultItem NewItem(VaultItemType type, string title, DateTimeOffset created, bool favourite, params string[] tags)
    {
        VaultItem item = new VaultItem { Id = Guid.NewGuid(), Type = type, Title = title, CreatedAt = created, UpdatedAt = created, Favourite = favourite };
        item.Tags.AddRange(tags);
        return item;
    }

    private static void Set(VaultItem item, string name, VaultFieldKind kind, string value, DateTimeOffset at)
    {
        item.SetField(name, kind, SecretText.FromString(value), at);
    }
    #endregion

    #region Static Methods
    /// <summary>
    /// The seven subscriptions of the Figma frames, dated from today: one of each status.
    /// </summary>
    private static SubscriptionBook SampleBook(DateOnly today)
    {
        DateOnly contosoDue = today.AddDays(2);
        List<SubscriptionPayment> contosoPayments = [];

        for (int monthsBack = 5; monthsBack >= 1; monthsBack--)
        {
            DateOnly due = contosoDue.AddMonths(-monthsBack);
            bool skipped = monthsBack == 3;
            decimal amount = monthsBack > 3 ? 11.99m : 12.99m;
            contosoPayments.Add(new SubscriptionPayment(due, due, skipped ? 0m : amount, "USD", skipped ? PaymentKind.Skipped : PaymentKind.Paid));
        }

        Subscription[] subscriptions =
        [
            new Subscription { Name = "Contoso Stream", Amount = 12.99m, Currency = "USD", Cycle = BillingCycle.Monthly, NextDue = contosoDue, AnchorDay = contosoDue.Day, StartDate = contosoDue.AddMonths(-21), Category = "Entertainment", PaymentMethod = "Personal Visa", Reminders = [3, 1], ManageUrl = "https://contoso.example/account", Notes = "Family plan.", Payments = contosoPayments, PriceChanges = [new SubscriptionPriceChange(contosoDue.AddMonths(-3), 11.99m, 12.99m)] },
            new Subscription { Name = "Adatum News", Amount = 6.50m, Currency = "EUR", Cycle = BillingCycle.Weekly, NextDue = today.AddDays(3), AnchorDay = today.AddDays(3).Day, StartDate = today.AddDays(-200), Category = "News", PaymentMethod = "Personal Visa", Reminders = [1] },
            new Subscription { Name = "Fabrikam Fitness", Amount = 24.00m, Currency = "EUR", Cycle = BillingCycle.Quarterly, NextDue = today.AddDays(5), AnchorDay = today.AddDays(5).Day, StartDate = today.AddDays(-25), Status = SubscriptionStatus.FreeTrial, TrialEndsOn = today.AddDays(5), Category = "Health and fitness", PaymentMethod = "PayPal", Reminders = [7, 3, 1], ManageUrl = "https://fabrikam.example/account", Notes = "Trial started at the gym front desk." },
            new Subscription { Name = "Northwind Cloud Storage", Amount = 99.00m, Currency = "USD", Cycle = BillingCycle.Yearly, NextDue = today.AddDays(15), AnchorDay = today.AddDays(15).Day, StartDate = today.AddDays(15).AddYears(-2), Category = "Cloud and software", PaymentMethod = "Work card", Reminders = [7] },
            new Subscription { Name = "Litware VPN", Amount = 4.99m, Currency = "USD", Cycle = BillingCycle.Monthly, NextDue = today.AddDays(12), AnchorDay = today.AddDays(12).Day, StartDate = today.AddDays(-400), Status = SubscriptionStatus.Cancelled, CancelledOn = today.AddDays(-4), Category = "Cloud and software", PaymentMethod = "PayPal", RenewsAutomatically = false },
            new Subscription { Name = "Tailspin Music", Amount = 10.99m, Currency = "USD", Cycle = BillingCycle.Monthly, NextDue = today.AddDays(12), AnchorDay = today.AddDays(12).Day, StartDate = today.AddDays(-300), Status = SubscriptionStatus.Paused, PausedOn = today.AddDays(-18), Category = "Music", PaymentMethod = "Personal Visa" },
            new Subscription { Name = "Woodgrove Domain", Amount = 15.00m, Currency = "USD", Cycle = BillingCycle.Yearly, NextDue = today.AddDays(-9), AnchorDay = today.AddDays(-9).Day, StartDate = today.AddDays(-9).AddYears(-3), Status = SubscriptionStatus.Expired, Category = "Cloud and software", PaymentMethod = "Work card", RenewsAutomatically = false }
        ];

        return new SubscriptionBook { HomeCurrency = "EUR", Rates = new Dictionary<string, decimal> { ["USD"] = 0.92m }, Subscriptions = subscriptions };
    }
    #endregion
}
