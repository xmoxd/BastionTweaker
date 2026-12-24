using System.Security.Cryptography;
using System.Text;
using Bastion.Vault.Crypto;
using Bastion.Vault.Enums;
using Bastion.Vault.Format;
using Bastion.Vault.Model;
using NSec.Cryptography;

namespace Bastion.Vault.Services;

/// <summary>
/// An unlocked vault: the vault key in an NSec <see cref="Key"/> (libsodium guarded
/// memory), the decrypted index and the still-encrypted items. Items are decrypted one at
/// a time when opened. Disposing the session wipes the key and forgets the index.
///
/// Key hierarchy: the master password goes through Argon2id to the password key, and the
/// recovery key through HKDF-SHA256 to the recovery wrapping key; each wraps the same
/// random 256-bit vault key. The vault key seals the index and every item, each with a
/// fresh nonce. What each seal is bound to (its associated data):
/// - the password's copy: the header (version, Argon2id settings, salt, vault id);
/// - the recovery copy: the vault id;
/// - the index: everything before it (header, generation, time saved, both copies);
/// - an item: the vault id, the item id and its revision; the index also holds each
///   item's revision and the SHA-256 of its sealed bytes.
/// </summary>
public sealed class VaultSession : IDisposable
{
    #region Static Fields
    private static readonly byte[] recoveryWrapPurpose = "BSTV recovery wrap"u8.ToArray();
    private static readonly byte[] recoveryKeyInfo = "Bastion vault recovery key v1"u8.ToArray();
    private static readonly byte[] itemPurpose = "BSTV item"u8.ToArray();
    private static readonly byte[] sealedCopyPurpose = "BSTV sealed copy"u8.ToArray();
    #endregion

    #region Fields
    private readonly VaultDocument document;
    private readonly List<VaultIndexEntry> entries;
    private Key? vaultKey;
    #endregion

    #region Properties
    public Guid VaultId
    {
        get
        {
            return document.Header.VaultId;
        }
    }

    public ulong Generation
    {
        get
        {
            return document.Generation;
        }
    }

    public KdfParameters Kdf
    {
        get
        {
            return document.Header.Kdf;
        }
    }

    public IReadOnlyList<VaultIndexEntry> Entries
    {
        get
        {
            return entries;
        }
    }

    public bool IsOpen
    {
        get
        {
            return vaultKey != null;
        }
    }
    #endregion

    private VaultSession(VaultDocument document, Key vaultKey, List<VaultIndexEntry> entries)
    {
        this.document = document;
        this.vaultKey = vaultKey;
        this.entries = entries;
    }

    #region Public Methods
    public VaultIndexEntry? Entry(Guid id)
    {
        return entries.FirstOrDefault(entry => entry.Id == id);
    }

    /// <summary>
    /// Decrypts one item. Its sealed bytes must match the revision and digest the index
    /// holds, so an older copy of the item put in its place is refused.
    /// </summary>
    public VaultItem Open(Guid id)
    {
        Key key = RequireKey();
        VaultIndexEntry entry = Entry(id) ?? throw new KeyNotFoundException("The item is not in the vault.");

        if (!document.Items.TryGetValue(id, out SealedItem? sealedItem) || sealedItem.Revision != entry.Revision || !string.Equals(Digest(sealedItem.Sealed), entry.Digest, StringComparison.Ordinal))
            throw new VaultFormatException(VaultFormatError.Damaged);

        byte[] plaintext = VaultCrypto.Open(key, ItemData(id, sealedItem.Revision), sealedItem.Sealed) ?? throw new VaultFormatException(VaultFormatError.Damaged);

        try
        {
            return ItemCodec.Read(id, plaintext);
        }
        finally
        {
            CryptographicOperations.ZeroMemory(plaintext);
        }
    }

    /// <summary>
    /// Seals the item as its next revision and updates its index entry. Nothing is written
    /// to disk until <see cref="Serialize"/>.
    /// </summary>
    public VaultIndexEntry Save(VaultItem item, DateTimeOffset now)
    {
        Key key = RequireKey();
        VaultIndexEntry? existing = Entry(item.Id);

        if (existing == null && entries.Count >= VaultLimits.MaximumItemCount)
            throw new InvalidOperationException("The vault holds as many items as it can.");

        uint revision = existing == null ? 1 : existing.Revision + 1;

        if (existing == null)
            item.CreatedAt = now;

        item.UpdatedAt = now;
        ByteWriter writer = new ByteWriter(1024);
        byte[] sealedBytes;

        try
        {
            ItemCodec.Write(item, writer);

            if (writer.Length > VaultLimits.MaximumItemBytes)
                throw new InvalidOperationException("The item is too large.");

            sealedBytes = VaultCrypto.Seal(key, ItemData(item.Id, revision), writer.WrittenSpan());
        }
        finally
        {
            writer.Clear();
        }

        document.Items[item.Id] = new SealedItem(revision, sealedBytes);
        VaultIndexEntry entry = new VaultIndexEntry
        {
            Id = item.Id,
            Type = item.Type,
            Title = item.Title,
            Subtitle = SubtitleOf(item),
            Tags = [.. item.Tags],
            Favourite = item.Favourite,
            CreatedAt = item.CreatedAt,
            UpdatedAt = now,
            ExpiresAt = item.ExpiresAt,
            Revision = revision,
            Digest = Digest(sealedBytes),
            AttachmentIds = [.. item.Attachments.Select(attachment => attachment.Id)]
        };

        if (existing != null)
            entries.Remove(existing);

        entries.Add(entry);
        return entry;
    }

    public bool Delete(Guid id)
    {
        RequireKey();
        VaultIndexEntry? existing = Entry(id);

        if (existing == null)
            return false;

        entries.Remove(existing);
        document.Items.Remove(id);
        return true;
    }

    /// <summary>
    /// Puts a backup's items and index in place of the current ones. The current header and
    /// both wrapped copies of the key stay, so the vault still opens with today's master
    /// password and recovery key. The backup must be of this vault and open with its key.
    /// </summary>
    public void RestoreFrom(VaultDocument backup)
    {
        Key key = RequireKey();

        if (backup.Header.VaultId != VaultId)
            throw new VaultFormatException(VaultFormatError.Damaged);

        List<VaultIndexEntry> restored = CheckedEntries(backup, key);
        document.Items.Clear();

        foreach ((Guid id, SealedItem item) in backup.Items)
            document.Items[id] = item;

        entries.Clear();
        entries.AddRange(restored);
        document.Generation = Math.Max(document.Generation, backup.Generation);
    }

    /// <summary>
    /// Removes every item, for an import that replaces the vault's contents.
    /// </summary>
    public void Clear()
    {
        RequireKey();
        entries.Clear();
        document.Items.Clear();
    }

    /// <summary>
    /// Makes the next save's generation higher than <paramref name="generation"/>.
    /// </summary>
    public void RaiseGeneration(ulong generation)
    {
        document.Generation = Math.Max(document.Generation, generation);
    }

    /// <summary>
    /// The attachment ids the current index refers to.
    /// </summary>
    public HashSet<Guid> AttachmentIds()
    {
        return [.. entries.SelectMany(entry => entry.AttachmentIds)];
    }

    /// <summary>
    /// Wraps the same vault key under a key from the new password, with a new salt and the
    /// given settings. No item is decrypted or encrypted again.
    /// </summary>
    public void ChangePassword(ReadOnlySpan<char> newPassword, KdfParameters kdf)
    {
        Key key = RequireKey();
        VaultHeader header = document.Header with { Kdf = kdf, Salt = VaultCrypto.RandomBytes(VaultLimits.SaltLength) };

        using (Key passwordKey = VaultCrypto.DeriveFromPassword(newPassword, header.Salt, kdf))
            document.PasswordWrap = VaultCrypto.WrapKey(passwordKey, key, header.ToBytes());

        document.Header = header;
    }

    /// <summary>
    /// Makes a new recovery key, replacing the old one. Returns it formatted for showing.
    /// </summary>
    public string ReplaceRecoveryKey()
    {
        Key key = RequireKey();
        byte[] recovery = RecoveryKey.Generate();

        try
        {
            document.RecoveryWrap = WrapForRecovery(key, recovery, document.Header.VaultId);
            return RecoveryKey.Format(recovery);
        }
        finally
        {
            CryptographicOperations.ZeroMemory(recovery);
        }
    }

    /// <summary>
    /// Seals the index under the next generation and returns the whole file.
    /// </summary>
    public byte[] Serialize(DateTimeOffset now)
    {
        Key key = RequireKey();
        document.Generation++;
        document.SavedAt = now;
        byte[] index = IndexCodec.Write(entries);
        document.SealedIndex = VaultCrypto.Seal(key, document.PrefixBytes(), index);
        return document.ToBytes();
    }

    /// <summary>
    /// The vault key sealed under a key only a Windows Hello operation can produce, for
    /// unlocking again after "Lock now" or the idle lock. It stays in memory only.
    /// </summary>
    public byte[] SealCopy(Key wrappingKey)
    {
        return VaultCrypto.WrapKey(wrappingKey, RequireKey(), SealedCopyData(VaultId));
    }

    /// <summary>
    /// Seals bytes with the vault key, for attachments' keys and other data bound to this
    /// vault. <paramref name="purpose"/> names what the bytes are.
    /// </summary>
    public byte[] SealData(ReadOnlySpan<byte> purpose, ReadOnlySpan<byte> plaintext)
    {
        return VaultCrypto.Seal(RequireKey(), BoundData(purpose), plaintext);
    }

    public byte[]? OpenData(ReadOnlySpan<byte> purpose, ReadOnlySpan<byte> sealedBytes)
    {
        return VaultCrypto.Open(RequireKey(), BoundData(purpose), sealedBytes);
    }

    /// <summary>
    /// The vault key itself, for an operation that must keep it while it runs, such as
    /// reading the index of a backup. It is the session's key: do not dispose it.
    /// </summary>
    public Key VaultKey()
    {
        return RequireKey();
    }

    public void Dispose()
    {
        vaultKey?.Dispose();
        vaultKey = null;
        entries.Clear();
    }
    #endregion

    #region Private Methods
    private Key RequireKey()
    {
        return vaultKey ?? throw new ObjectDisposedException(nameof(VaultSession), "The vault is locked.");
    }

    private byte[] BoundData(ReadOnlySpan<byte> purpose)
    {
        byte[] data = new byte[purpose.Length + VaultLimits.IdLength];
        purpose.CopyTo(data);
        VaultId.TryWriteBytes(data.AsSpan(purpose.Length));
        return data;
    }

    private byte[] ItemData(Guid itemId, uint revision)
    {
        return ItemBinding(VaultId, itemId, revision);
    }
    #endregion

    #region Static Methods
    /// <summary>
    /// A new vault with the given settings. Returns the session and the recovery key, to be
    /// shown once.
    /// </summary>
    public static (VaultSession Session, string RecoveryKey) Create(ReadOnlySpan<char> password, KdfParameters kdf)
    {
        if (password.Length < VaultLimits.MasterPasswordMinimumLength)
            throw new ArgumentException($"The master password needs at least {VaultLimits.MasterPasswordMinimumLength} characters.", nameof(password));

        VaultHeader header = VaultHeader.CreateNew(kdf);
        Key key = VaultCrypto.CreateKey();
        byte[] recovery = RecoveryKey.Generate();

        try
        {
            byte[] passwordWrap;

            using (Key passwordKey = VaultCrypto.DeriveFromPassword(password, header.Salt, kdf))
                passwordWrap = VaultCrypto.WrapKey(passwordKey, key, header.ToBytes());

            VaultDocument document = new VaultDocument(header, passwordWrap, WrapForRecovery(key, recovery, header.VaultId));
            return (new VaultSession(document, key, []), RecoveryKey.Format(recovery));
        }
        catch
        {
            key.Dispose();
            throw;
        }
        finally
        {
            CryptographicOperations.ZeroMemory(recovery);
        }
    }

    public static VaultSession Unlock(VaultDocument document, ReadOnlySpan<char> password)
    {
        Key? key;

        using (Key passwordKey = VaultCrypto.DeriveFromPassword(password, document.Header.Salt, document.Header.Kdf))
            key = VaultCrypto.UnwrapKey(passwordKey, document.PasswordWrap, document.Header.ToBytes());

        return Open(document, key ?? throw new VaultFormatException(VaultFormatError.WrongPassword));
    }

    public static VaultSession UnlockWithRecoveryKey(VaultDocument document, string recoveryKeyText)
    {
        byte[] recovery = RecoveryKey.Parse(recoveryKeyText) ?? throw new VaultFormatException(VaultFormatError.WrongPassword);

        try
        {
            Key? key;

            using (Key recoveryKey = RecoveryWrappingKey(recovery, document.Header.VaultId))
                key = VaultCrypto.UnwrapKey(recoveryKey, document.RecoveryWrap, RecoveryData(document.Header.VaultId));

            return Open(document, key ?? throw new VaultFormatException(VaultFormatError.WrongPassword));
        }
        finally
        {
            CryptographicOperations.ZeroMemory(recovery);
        }
    }

    /// <summary>
    /// Unlocks with a copy sealed by <see cref="SealCopy"/>, after a Windows Hello
    /// operation produced <paramref name="wrappingKey"/> again.
    /// </summary>
    public static VaultSession UnlockWithSealedCopy(VaultDocument document, Key wrappingKey, ReadOnlySpan<byte> sealedCopy)
    {
        Key key = VaultCrypto.UnwrapKey(wrappingKey, sealedCopy, SealedCopyData(document.Header.VaultId)) ?? throw new VaultFormatException(VaultFormatError.WrongPassword);
        return Open(document, key);
    }

    /// <summary>
    /// Reads the index of another file of the same vault (a backup) with this session's
    /// key, to see which attachments it refers to. Nothing in the session changes.
    /// </summary>
    public static List<VaultIndexEntry> ReadIndex(VaultDocument document, Key vaultKey)
    {
        byte[] index = VaultCrypto.Open(vaultKey, document.PrefixBytes(), document.SealedIndex) ?? throw new VaultFormatException(VaultFormatError.Damaged);
        return IndexCodec.Read(index);
    }

    public static byte[] ItemBinding(Guid vaultId, Guid itemId, uint revision)
    {
        byte[] data = new byte[itemPurpose.Length + 2 * VaultLimits.IdLength + sizeof(uint)];
        itemPurpose.CopyTo(data, 0);
        vaultId.TryWriteBytes(data.AsSpan(itemPurpose.Length));
        itemId.TryWriteBytes(data.AsSpan(itemPurpose.Length + VaultLimits.IdLength));
        System.Buffers.Binary.BinaryPrimitives.WriteUInt32LittleEndian(data.AsSpan(itemPurpose.Length + 2 * VaultLimits.IdLength), revision);
        return data;
    }

    public static string Digest(ReadOnlySpan<byte> sealedBytes)
    {
        return Convert.ToHexStringLower(SHA256.HashData(sealedBytes));
    }

    private static VaultSession Open(VaultDocument document, Key key)
    {
        try
        {
            return new VaultSession(document, key, CheckedEntries(document, key));
        }
        catch
        {
            key.Dispose();
            throw;
        }
    }

    /// <summary>
    /// The index, checked against the items: one sealed copy per entry, each with the
    /// entry's revision and digest, and nothing else.
    /// </summary>
    private static List<VaultIndexEntry> CheckedEntries(VaultDocument document, Key key)
    {
        List<VaultIndexEntry> entries = ReadIndex(document, key);

        if (entries.Count != document.Items.Count)
            throw new VaultFormatException(VaultFormatError.Damaged);

        foreach (VaultIndexEntry entry in entries)
        {
            if (!document.Items.TryGetValue(entry.Id, out SealedItem? sealedItem) || sealedItem.Revision != entry.Revision || !string.Equals(Digest(sealedItem.Sealed), entry.Digest, StringComparison.Ordinal))
                throw new VaultFormatException(VaultFormatError.Damaged);
        }

        return entries;
    }

    private static byte[] WrapForRecovery(Key key, ReadOnlySpan<byte> recovery, Guid vaultId)
    {
        using Key recoveryKey = RecoveryWrappingKey(recovery, vaultId);
        return VaultCrypto.WrapKey(recoveryKey, key, RecoveryData(vaultId));
    }

    private static Key RecoveryWrappingKey(ReadOnlySpan<byte> recovery, Guid vaultId)
    {
        return VaultCrypto.DeriveFromSecret(recovery, vaultId.ToByteArray(), recoveryKeyInfo);
    }

    private static byte[] RecoveryData(Guid vaultId)
    {
        return [.. recoveryWrapPurpose, .. vaultId.ToByteArray()];
    }

    private static byte[] SealedCopyData(Guid vaultId)
    {
        return [.. sealedCopyPurpose, .. vaultId.ToByteArray()];
    }

    private static string SubtitleOf(VaultItem item)
    {
        string? name = item.Type switch
        {
            VaultItemType.Password => VaultFieldNames.Username,
            VaultItemType.AccessToken => VaultFieldNames.Service,
            _ => null
        };

        if (item.Type is VaultItemType.Certificate or VaultItemType.File && item.Attachments.Count > 0)
            return item.Attachments[0].FileName;

        VaultField? field = name == null ? null : item.Field(name);

        if (field != null && field.Kind != VaultFieldKind.Secret)
            return Encoding.UTF8.GetString(field.Value.Bytes);

        return string.Empty;
    }
    #endregion
}
