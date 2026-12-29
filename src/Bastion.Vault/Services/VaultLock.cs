using System.Security.Cryptography;
using System.Text;
using Bastion.Vault.Crypto;
using Bastion.Vault.Enums;
using Bastion.Vault.Interfaces;
using Bastion.Vault.Model;
using NSec.Cryptography;

namespace Bastion.Vault.Services;

/// <summary>
/// Decides what each kind of lock keeps, and unlocks with Windows Hello.
///
/// With Windows Hello on, unlocking with the master password is followed by one Windows
/// Hello signature over a fixed challenge for this vault. That signature, through HKDF,
/// gives a key that seals a copy of the vault key; the signature and that key are wiped
/// at once and only the sealed copy stays, in memory only. "Lock now" and the idle lock
/// keep the sealed copy, so Windows Hello can produce the same signature again and open
/// it. A Windows lock, sleep, a switch of user and closing Bastion wipe it too, so the
/// master password is needed. With Windows Hello off or unavailable every lock wipes
/// everything. A yes-or-no consent prompt could not do this: without the signature there
/// is no key to open the sealed copy.
/// </summary>
public sealed class VaultLock : IDisposable
{
    #region Constants
    private const string CredentialPrefix = "Bastion vault ";
    #endregion

    #region Static Fields
    private static readonly byte[] challengeLabel = Encoding.UTF8.GetBytes("BSTV hello challenge");
    private static readonly byte[] keyInfo = Encoding.UTF8.GetBytes("BSTV hello key");
    #endregion

    #region Fields
    private readonly VaultStore store;
    private readonly IHelloSigner signer;
    private byte[]? sealedCopy;
    private Guid sealedVaultId;
    #endregion

    public VaultLock(VaultStore store, IHelloSigner signer)
    {
        this.store = store;
        this.signer = signer;
    }

    #region Properties
    /// <summary>
    /// Whether the person turned Windows Hello on in the vault settings.
    /// </summary>
    public bool HelloEnabled { get; set; }

    /// <summary>
    /// True while locked with a sealed copy that Windows Hello can open.
    /// </summary>
    public bool CanUnlockWithHello
    {
        get
        {
            return HelloEnabled && sealedCopy != null && !store.IsUnlocked;
        }
    }
    #endregion

    #region Public Methods
    /// <summary>
    /// After a master-password unlock: asks Windows Hello once and keeps the sealed copy.
    /// Returns false when Windows Hello is off, declined or unavailable; the vault stays
    /// unlocked either way.
    /// </summary>
    public async Task<bool> PrepareHelloAsync(CancellationToken cancellationToken)
    {
        Forget();

        if (!HelloEnabled || store.Session == null)
            return false;

        Guid vaultId = store.Session.VaultId;
        using Key? key = await DeriveAsync(vaultId, cancellationToken);

        if (key == null || store.Session == null || store.Session.VaultId != vaultId)
            return false;

        sealedCopy = store.Session.SealCopy(key);
        sealedVaultId = vaultId;
        return true;
    }

    public void Lock(VaultLockReason reason)
    {
        bool keep = HelloEnabled && reason is VaultLockReason.LockNow or VaultLockReason.Idle or VaultLockReason.Hidden;

        if (!keep)
            Forget();

        store.Lock();
    }

    public async Task<VaultUnlockResult> UnlockWithHelloAsync(CancellationToken cancellationToken)
    {
        if (!CanUnlockWithHello)
            return VaultUnlockResult.Of(VaultUnlockOutcome.Refused);

        using Key? key = await DeriveAsync(sealedVaultId, cancellationToken);

        if (key == null || sealedCopy == null)
            return VaultUnlockResult.Of(VaultUnlockOutcome.Refused);

        VaultUnlockResult result = store.UnlockWithSealedCopy(key, sealedCopy);

        if (result.Outcome != VaultUnlockOutcome.Unlocked)
            Forget();

        return result;
    }

    /// <summary>
    /// Turning Windows Hello off removes its credential and the sealed copy.
    /// </summary>
    public async Task TurnOffHelloAsync(CancellationToken cancellationToken)
    {
        HelloEnabled = false;
        Guid? vaultId = store.Session?.VaultId ?? (sealedCopy != null ? sealedVaultId : null);
        Forget();

        if (vaultId != null)
            await signer.DeleteAsync(CredentialName(vaultId.Value), cancellationToken);
    }

    public void Forget()
    {
        if (sealedCopy != null)
            CryptographicOperations.ZeroMemory(sealedCopy);

        sealedCopy = null;
    }

    public void Dispose()
    {
        Forget();
    }
    #endregion

    #region Private Methods
    private async Task<Key?> DeriveAsync(Guid vaultId, CancellationToken cancellationToken)
    {
        byte[] id = vaultId.ToByteArray();
        byte[] challenge = [.. challengeLabel, .. id];
        byte[]? signature = await signer.SignAsync(CredentialName(vaultId), challenge, cancellationToken);

        if (signature == null || signature.Length == 0)
            return null;

        try
        {
            return VaultCrypto.DeriveFromSecret(signature, id, keyInfo);
        }
        finally
        {
            CryptographicOperations.ZeroMemory(signature);
        }
    }
    #endregion

    #region Static Methods
    public static string CredentialName(Guid vaultId)
    {
        return CredentialPrefix + vaultId.ToString("N");
    }
    #endregion
}
