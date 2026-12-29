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
    #region Constants
    private const string InvalidNameMessage = "A folder name needs 1 to 100 characters and no \"/\".";
    private const string TooDeepMessage = "Folders can go 10 levels deep.";
    private const string NameTakenMessage = "There is already a folder of that name there.";
    #endregion

    #region Static Fields
    private static readonly byte[] recoveryWrapPurpose = "BSTV recovery wrap"u8.ToArray();
    private static readonly byte[] recoveryKeyInfo = "Bastion vault recovery key v1"u8.ToArray();
    private static readonly byte[] itemPurpose = "BSTV item"u8.ToArray();
    private static readonly byte[] sealedCopyPurpose = "BSTV sealed copy"u8.ToArray();
    #endregion

    #region Fields
    private readonly VaultDocument document;
    private readonly List<VaultIndexEntry> entries;
    private readonly List<string> folders;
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

    /// <summary>
    /// Every folder by its whole path, sorted, each folder that holds another included.
    /// </summary>
    public IReadOnlyList<string> Folders
    {
        get
        {
            return folders;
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

    private VaultSession(VaultDocument document, Key vaultKey, VaultIndexContents contents)
    {
        this.document = document;
        this.vaultKey = vaultKey;
        entries = contents.Entries;
        folders = contents.Folders;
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
        return Seal(item, now, true);
    }

    /// <summary>
    /// Makes a folder inside <paramref name="parent"/> (empty for the top of the vault) and
    /// returns its path. A folder of that name already there is returned as it is.
    /// </summary>
    public string CreateFolder(string parent, string name)
    {
        RequireKey();
        string clean = VaultFolders.CleanName(name) ?? throw new ArgumentException(InvalidNameMessage, nameof(name));
        string path = VaultFolders.Join(ExistingFolder(parent, true), clean);
        string? existing = folders.FirstOrDefault(folder => VaultFolders.Comparer.Equals(folder, path));

        if (existing != null)
            return existing;

        if (VaultFolders.Depth(path) > VaultFolders.MaximumDepth)
            throw new InvalidOperationException(TooDeepMessage);

        if (folders.Count >= VaultFolders.MaximumFolderCount)
            throw new InvalidOperationException("The vault holds as many folders as it can.");

        SetFolders(folders.Append(path));
        return path;
    }

    /// <summary>
    /// Gives a folder a new name, with every folder and item inside it. Refused when the
    /// folder that holds it already has another folder of that name.
    /// </summary>
    public string RenameFolder(string path, string newName, DateTimeOffset now)
    {
        RequireKey();
        string from = ExistingFolder(path, false);
        string clean = VaultFolders.CleanName(newName) ?? throw new ArgumentException(InvalidNameMessage, nameof(newName));
        string to = VaultFolders.Join(VaultFolders.Parent(from), clean);

        if (!VaultFolders.Comparer.Equals(from, to) && folders.Any(folder => VaultFolders.Comparer.Equals(folder, to)))
            throw new InvalidOperationException(NameTakenMessage);

        Refile(from, to, now);
        return to;
    }

    /// <summary>
    /// Moves a folder, with everything inside it, into <paramref name="newParent"/> (empty
    /// for the top of the vault). Refused into itself, into a folder inside it, or where a
    /// folder of the same name already is.
    /// </summary>
    public string MoveFolder(string path, string newParent, DateTimeOffset now)
    {
        RequireKey();
        string from = ExistingFolder(path, false);
        string parent = ExistingFolder(newParent, true);

        if (VaultFolders.IsInside(parent, from))
            throw new InvalidOperationException("A folder cannot go inside itself.");

        string to = VaultFolders.Join(parent, VaultFolders.Name(from));

        if (VaultFolders.Comparer.Equals(from, to))
            return from;

        if (folders.Any(folder => VaultFolders.Comparer.Equals(folder, to)))
            throw new InvalidOperationException(NameTakenMessage);

        int deepest = folders.Where(folder => VaultFolders.IsInside(folder, from)).Max(VaultFolders.Depth) - VaultFolders.Depth(from) + VaultFolders.Depth(to);

        if (deepest > VaultFolders.MaximumDepth)
            throw new InvalidOperationException(TooDeepMessage);

        Refile(from, to, now);
        return to;
    }

    /// <summary>
    /// Removes a folder. Nothing in it is deleted: its items and folders move up into the
    /// folder that held it, joining a folder of the same name there if there is one.
    /// </summary>
    public void DeleteFolder(string path, DateTimeOffset now)
    {
        RequireKey();
        string removed = ExistingFolder(path, false);
        string parent = VaultFolders.Parent(removed);
        List<string> kept = [.. folders.Where(folder => !VaultFolders.IsInside(folder, removed))];
        List<string> movedUp = [.. folders.Where(folder => VaultFolders.IsInside(folder, removed) && !VaultFolders.Comparer.Equals(folder, removed)).Select(folder => Canonical(VaultFolders.Rebase(folder, removed, parent), kept))];
        List<VaultIndexEntry> inside = [.. entries.Where(entry => entry.Folder.Length > 0 && VaultFolders.IsInside(entry.Folder, removed))];
        SetFolders(kept.Concat(movedUp));

        foreach (VaultIndexEntry entry in inside)
            MoveItem(entry.Id, VaultFolders.Rebase(entry.Folder, removed, parent), now);
    }

    /// <summary>
    /// Puts items in <paramref name="folder"/> (empty for none). Items already there are
    /// left as they are.
    /// </summary>
    public void MoveItems(IEnumerable<Guid> ids, string folder, DateTimeOffset now)
    {
        RequireKey();
        string target = ExistingFolder(folder, true);

        foreach (Guid id in ids.Distinct().ToList())
        {
            VaultIndexEntry entry = Entry(id) ?? throw new KeyNotFoundException("The item is not in the vault.");

            if (!string.Equals(entry.Folder, target, StringComparison.Ordinal))
                MoveItem(id, target, now);
        }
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

        VaultIndexContents restored = CheckedContents(backup, key);
        document.Items.Clear();

        foreach ((Guid id, SealedItem item) in backup.Items)
            document.Items[id] = item;

        entries.Clear();
        entries.AddRange(restored.Entries);
        folders.Clear();
        folders.AddRange(restored.Folders);
        document.Generation = Math.Max(document.Generation, backup.Generation);
    }

    /// <summary>
    /// Removes every item and folder, for an import that replaces the vault's contents.
    /// </summary>
    public void Clear()
    {
        RequireKey();
        entries.Clear();
        folders.Clear();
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
        byte[] index = IndexCodec.Write(entries, folders);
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
        folders.Clear();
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

    /// <summary>
    /// Seals the item as its next revision and updates its index entry. A move between
    /// folders keeps the time the item last changed, so the list's order does not change.
    /// </summary>
    private VaultIndexEntry Seal(VaultItem item, DateTimeOffset now, bool changed)
    {
        Key key = RequireKey();
        VaultIndexEntry? existing = Entry(item.Id);

        if (existing == null && entries.Count >= VaultLimits.MaximumItemCount)
            throw new InvalidOperationException("The vault holds as many items as it can.");

        if (!VaultFolders.IsValidPath(item.Folder))
            throw new ArgumentException("The item's folder is not a valid folder path.", nameof(item));

        item.Folder = Canonical(item.Folder, folders);

        if (item.Folder.Length > 0 && !folders.Any(folder => VaultFolders.Comparer.Equals(folder, item.Folder)) && folders.Count >= VaultFolders.MaximumFolderCount)
            throw new InvalidOperationException("The vault holds as many folders as it can.");

        uint revision = existing == null ? 1 : existing.Revision + 1;

        if (existing == null)
            item.CreatedAt = now;

        if (changed || existing == null)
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
            Folder = item.Folder,
            CreatedAt = item.CreatedAt,
            UpdatedAt = item.UpdatedAt,
            ExpiresAt = item.ExpiresAt,
            Revision = revision,
            Digest = Digest(sealedBytes),
            AttachmentIds = [.. item.Attachments.Select(attachment => attachment.Id)]
        };

        if (existing != null)
            entries.Remove(existing);

        entries.Add(entry);

        if (item.Folder.Length > 0)
            SetFolders(folders.Append(item.Folder));

        return entry;
    }

    /// <summary>
    /// Opens the item, puts it in <paramref name="folder"/> and seals it again.
    /// </summary>
    private void MoveItem(Guid id, string folder, DateTimeOffset now)
    {
        using VaultItem item = Open(id);
        item.Folder = folder;
        Seal(item, now, false);
    }

    /// <summary>
    /// Moves the folder <paramref name="from"/>, every folder inside it and every item in
    /// them to <paramref name="to"/>.
    /// </summary>
    private void Refile(string from, string to, DateTimeOffset now)
    {
        List<VaultIndexEntry> inside = [.. entries.Where(entry => entry.Folder.Length > 0 && VaultFolders.IsInside(entry.Folder, from))];
        SetFolders([.. folders.Select(folder => VaultFolders.IsInside(folder, from) ? VaultFolders.Rebase(folder, from, to) : folder)]);

        foreach (VaultIndexEntry entry in inside)
            MoveItem(entry.Id, VaultFolders.Rebase(entry.Folder, from, to), now);
    }

    /// <summary>
    /// The folder as the vault spells it. The empty path is allowed only when
    /// <paramref name="allowTop"/> is true.
    /// </summary>
    private string ExistingFolder(string path, bool allowTop)
    {
        if (path.Length == 0 && allowTop)
            return string.Empty;

        return folders.FirstOrDefault(folder => VaultFolders.Comparer.Equals(folder, path)) ?? throw new KeyNotFoundException("The folder is not in the vault.");
    }

    private void SetFolders(IEnumerable<string> next)
    {
        List<string> complete = VaultFolders.Complete(next);
        folders.Clear();
        folders.AddRange(complete);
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
            return (new VaultSession(document, key, new VaultIndexContents([], [])), RecoveryKey.Format(recovery));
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
        return ReadContents(document, vaultKey).Entries;
    }

    public static VaultIndexContents ReadContents(VaultDocument document, Key vaultKey)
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
            return new VaultSession(document, key, CheckedContents(document, key));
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
    private static VaultIndexContents CheckedContents(VaultDocument document, Key key)
    {
        VaultIndexContents contents = ReadContents(document, key);
        List<VaultIndexEntry> entries = contents.Entries;

        if (entries.Count != document.Items.Count)
            throw new VaultFormatException(VaultFormatError.Damaged);

        foreach (VaultIndexEntry entry in entries)
        {
            if (!document.Items.TryGetValue(entry.Id, out SealedItem? sealedItem) || sealedItem.Revision != entry.Revision || !string.Equals(Digest(sealedItem.Sealed), entry.Digest, StringComparison.Ordinal))
                throw new VaultFormatException(VaultFormatError.Damaged);
        }

        return contents;
    }

    /// <summary>
    /// The path with each of its folders spelled as <paramref name="known"/> spells it,
    /// where it has that folder.
    /// </summary>
    private static string Canonical(string path, IEnumerable<string> known)
    {
        if (path.Length == 0)
            return path;

        List<string> list = [.. known];
        string result = string.Empty;

        foreach (string name in path.Split(VaultFolders.Separator))
        {
            string candidate = VaultFolders.Join(result, name);
            result = list.FirstOrDefault(folder => VaultFolders.Comparer.Equals(folder, candidate)) ?? candidate;
        }

        return result;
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
