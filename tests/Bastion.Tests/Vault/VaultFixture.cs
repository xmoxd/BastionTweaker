using Bastion.Tests.Doubles;
using Bastion.Vault.Crypto;
using Bastion.Vault.Enums;
using Bastion.Vault.Model;
using Bastion.Vault.Services;

namespace Bastion.Tests.Vault;

/// <summary>
/// A vault in memory with Argon2id at its floor (64 MiB, 3 passes), so tests stay quick
/// while using the real settings path.
/// </summary>
public sealed class VaultFixture : IDisposable
{
    #region Constants
    public const string Password = "correct horse battery staple";
    #endregion

    #region Properties
    public MemoryVaultStorage Storage { get; } = new MemoryVaultStorage();

    public FixedTimeProvider Time { get; } = new FixedTimeProvider(new DateTimeOffset(2026, 12, 20, 9, 0, 0, TimeSpan.Zero));

    public VaultStore Store { get; }
    #endregion

    public VaultFixture()
    {
        Store = new VaultStore(Storage, Time, () => KdfParameters.Minimum);
    }

    #region Public Methods
    public string Create()
    {
        return Store.Create(Password);
    }

    public VaultStore Reopen()
    {
        return new VaultStore(Storage, Time, () => KdfParameters.Minimum);
    }

    public VaultIndexEntry AddPassword(string title, string username, string secret)
    {
        using VaultItem item = new VaultItem { Id = Guid.NewGuid(), Type = VaultItemType.Password, Title = title };
        item.SetField(VaultFieldNames.Username, VaultFieldKind.Text, SecretText.FromString(username), Time.GetUtcNow());
        item.SetField(VaultFieldNames.Password, VaultFieldKind.Secret, SecretText.FromString(secret), Time.GetUtcNow());
        return Store.Save(item);
    }

    public void Dispose()
    {
        Store.Dispose();
    }
    #endregion
}
