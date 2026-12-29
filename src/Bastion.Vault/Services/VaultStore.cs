using System.Globalization;
using System.Text.Json;
using Bastion.Core.Persistence;
using Bastion.Vault.Crypto;
using Bastion.Vault.Enums;
using Bastion.Vault.Format;
using Bastion.Vault.Interfaces;
using Bastion.Vault.Model;
using NSec.Cryptography;

namespace Bastion.Vault.Services;

/// <summary>
/// One user's vault on disk: creating, unlocking and locking it, saving changes with the
/// last ten versions kept as encrypted backups, attachments, and restoring a backup.
///
/// An attachment file is deleted only when neither the vault nor any kept backup refers
/// to it, so restoring any backup always finds its files; orphans go when backups rotate.
/// A wrong password makes the next try wait longer each time (1 s, 2 s, 4 s … up to five
/// minutes). That is a convenience limit inside the app only: a copied vault file is
/// protected by Argon2id, not by this delay.
/// </summary>
public sealed class VaultStore : IDisposable
{
    #region Constants
    public const int KeptBackups = 10;
    private const string BackupPrefix = "vault-";
    private const string BackupExtension = ".bastion";
    #endregion

    #region Static Fields
    private static readonly TimeSpan longestWait = TimeSpan.FromMinutes(5);
    #endregion

    #region Fields
    private readonly IVaultStorage storage;
    private readonly TimeProvider timeProvider;
    private readonly Func<KdfParameters> calibrate;
    private readonly HashSet<Guid> unsavedAttachments = [];
    private VaultSession? session;
    private bool openedWithRecoveryKey;
    #endregion

    #region Properties
    /// <summary>
    /// True when the vault's state file beside it could not be read. It is left as it is.
    /// </summary>
    public bool StateUnreadable { get; private set; }

    public VaultSession? Session
    {
        get
        {
            return session;
        }
    }

    public bool IsUnlocked
    {
        get
        {
            return session != null && session.IsOpen;
        }
    }

    public IVaultStorage Storage
    {
        get
        {
            return storage;
        }
    }
    #endregion

    public VaultStore(IVaultStorage storage, TimeProvider timeProvider, Func<KdfParameters> calibrate)
    {
        this.storage = storage;
        this.timeProvider = timeProvider;
        this.calibrate = calibrate;
    }

    #region Public Methods
    public bool Exists()
    {
        return storage.ReadVault() != null;
    }

    /// <summary>
    /// Creates the vault with Argon2id settings calibrated on this machine and returns the
    /// recovery key, which is shown once and never stored.
    /// </summary>
    public string Create(ReadOnlySpan<char> password)
    {
        if (Exists())
            throw new InvalidOperationException("A vault already exists for this Windows user.");

        (VaultSession created, string recoveryKey) = VaultSession.Create(password, calibrate());
        Replace(created);
        Persist();
        return recoveryKey;
    }

    /// <summary>
    /// The password arrives as a string because the password box gives it as one; that
    /// copy is outside what Bastion can wipe, as SECURITY.md lists.
    /// </summary>
    public VaultUnlockResult Unlock(string password)
    {
        return Unlock(document => VaultSession.Unlock(document, password));
    }

    public VaultUnlockResult UnlockWithRecoveryKey(string recoveryKey)
    {
        VaultUnlockResult result = Unlock(document => VaultSession.UnlockWithRecoveryKey(document, recoveryKey));
        openedWithRecoveryKey = result.Outcome == VaultUnlockOutcome.Unlocked;
        return result;
    }

    /// <summary>
    /// Whether the text is the master password, for confirming who is at the keyboard
    /// before an export. Only possible while the vault is open.
    /// </summary>
    public bool CheckPassword(ReadOnlySpan<char> password)
    {
        RequireSession();
        byte[]? bytes = storage.ReadVault();

        if (bytes == null)
            return false;

        try
        {
            using VaultSession check = VaultSession.Unlock(VaultDocument.Read(bytes), password);
            return true;
        }
        catch (VaultFormatException)
        {
            return false;
        }
    }

    /// <summary>
    /// Sets a new master password right after the vault was opened with the recovery key,
    /// when the old password is not known. The recovery key keeps working.
    /// </summary>
    public void SetPasswordAfterRecovery(ReadOnlySpan<char> newPassword)
    {
        VaultSession current = RequireSession();

        if (!openedWithRecoveryKey)
            throw new InvalidOperationException("The vault was not opened with the recovery key.");

        if (newPassword.Length < VaultLimits.MasterPasswordMinimumLength)
            throw new ArgumentException($"The master password needs at least {VaultLimits.MasterPasswordMinimumLength} characters.", nameof(newPassword));

        KdfParameters kdf = calibrate();
        current.ChangePassword(newPassword, MaxOf(kdf, current.Kdf));
        Persist();
        openedWithRecoveryKey = false;
    }

    /// <summary>
    /// Unlocks with a copy of the vault key that Windows Hello sealed, after "Lock now" or
    /// the idle lock. No wrong-password delay applies: a failed Windows Hello check never
    /// produces the key, so nothing can be guessed here.
    /// </summary>
    public VaultUnlockResult UnlockWithSealedCopy(Key wrappingKey, ReadOnlySpan<byte> sealedCopy)
    {
        byte[]? bytes = storage.ReadVault();

        if (bytes == null)
            return VaultUnlockResult.Of(VaultUnlockOutcome.NoVault);

        try
        {
            Replace(VaultSession.UnlockWithSealedCopy(VaultDocument.Read(bytes), wrappingKey, sealedCopy));
            return VaultUnlockResult.Of(VaultUnlockOutcome.Unlocked);
        }
        catch (VaultFormatException exception)
        {
            return new VaultUnlockResult(exception.Error == VaultFormatError.WrongPassword ? VaultUnlockOutcome.WrongPassword : VaultUnlockOutcome.Refused, VaultNotice.None, TimeSpan.Zero, exception.Error);
        }
    }

    /// <summary>
    /// How long before another password is accepted, from the wrong passwords in a row.
    /// </summary>
    public TimeSpan WaitBeforeNextTry()
    {
        VaultState? state = ReadState();

        if (state == null || state.FailedAttempts == 0 || state.LastFailureAt == null)
            return TimeSpan.Zero;

        TimeSpan remaining = state.LastFailureAt.Value + DelayAfter(state.FailedAttempts) - timeProvider.GetUtcNow();
        return remaining > TimeSpan.Zero ? remaining : TimeSpan.Zero;
    }

    /// <summary>
    /// Wipes the key and forgets the index. Safe to call when already locked.
    /// </summary>
    public void Lock()
    {
        openedWithRecoveryKey = false;
        session?.Dispose();
        session = null;
        unsavedAttachments.Clear();
    }

    public VaultItem Open(Guid id)
    {
        return RequireSession().Open(id);
    }

    public VaultIndexEntry Save(VaultItem item)
    {
        VaultIndexEntry entry = RequireSession().Save(item, timeProvider.GetUtcNow());

        foreach (VaultAttachment attachment in item.Attachments)
            unsavedAttachments.Remove(attachment.Id);

        Persist();
        return entry;
    }

    public bool Delete(Guid id)
    {
        if (!RequireSession().Delete(id))
            return false;

        Persist();
        return true;
    }

    public string CreateFolder(string parent, string name)
    {
        string path = RequireSession().CreateFolder(parent, name);
        Persist();
        return path;
    }

    public string RenameFolder(string path, string newName)
    {
        string renamed = RequireSession().RenameFolder(path, newName, timeProvider.GetUtcNow());
        Persist();
        return renamed;
    }

    public string MoveFolder(string path, string newParent)
    {
        string moved = RequireSession().MoveFolder(path, newParent, timeProvider.GetUtcNow());
        Persist();
        return moved;
    }

    /// <summary>
    /// Removes a folder; what was in it moves up one level and nothing is deleted.
    /// </summary>
    public void DeleteFolder(string path)
    {
        RequireSession().DeleteFolder(path, timeProvider.GetUtcNow());
        Persist();
    }

    public void MoveItems(IEnumerable<Guid> ids, string folder)
    {
        RequireSession().MoveItems(ids, folder, timeProvider.GetUtcNow());
        Persist();
    }

    /// <summary>
    /// Encrypts a file into the vault as it is read, in chunks. The attachment counts as
    /// in use until the item it was added to is saved or the vault locks.
    /// </summary>
    public async Task<VaultAttachment> AddAttachmentAsync(Stream source, string fileName, CancellationToken cancellationToken)
    {
        VaultSession current = RequireSession();
        Guid id = Guid.NewGuid();
        unsavedAttachments.Add(id);

        try
        {
            long length;

            await using (Stream destination = storage.CreateAttachment(id))
                length = await AttachmentCipher.EncryptAsync(source, destination, current, id, cancellationToken);

            return new VaultAttachment(id, Path.GetFileName(fileName), length);
        }
        catch
        {
            unsavedAttachments.Remove(id);
            storage.DeleteAttachment(id);
            throw;
        }
    }

    public async Task<long> ReadAttachmentAsync(Guid id, Stream destination, CancellationToken cancellationToken)
    {
        VaultSession current = RequireSession();
        await using Stream source = storage.OpenAttachment(id);
        return await AttachmentCipher.DecryptAsync(source, destination, current, id, cancellationToken);
    }

    /// <summary>
    /// Checks the current password, then wraps the vault key under the new one with
    /// settings calibrated again. Items are not encrypted again.
    /// </summary>
    public bool ChangePassword(ReadOnlySpan<char> currentPassword, ReadOnlySpan<char> newPassword)
    {
        VaultSession current = RequireSession();

        if (newPassword.Length < VaultLimits.MasterPasswordMinimumLength)
            throw new ArgumentException($"The master password needs at least {VaultLimits.MasterPasswordMinimumLength} characters.", nameof(newPassword));

        byte[]? bytes = storage.ReadVault();

        if (bytes == null)
            return false;

        try
        {
            using VaultSession check = VaultSession.Unlock(VaultDocument.Read(bytes), currentPassword);
        }
        catch (VaultFormatException)
        {
            return false;
        }

        KdfParameters kdf = calibrate();
        current.ChangePassword(newPassword, kdf.MemoryKiB >= current.Kdf.MemoryKiB && kdf.Passes >= current.Kdf.Passes ? kdf : MaxOf(kdf, current.Kdf));
        Persist();
        return true;
    }

    public string ReplaceRecoveryKey()
    {
        string recoveryKey = RequireSession().ReplaceRecoveryKey();
        Persist();
        return recoveryKey;
    }

    /// <summary>
    /// Saves now; the current file becomes a backup.
    /// </summary>
    public void BackUpNow()
    {
        RequireSession();
        Persist();
    }

    public IReadOnlyList<VaultBackupFile> Backups()
    {
        return storage.ListBackups();
    }

    /// <summary>
    /// The kept backups of this vault, newest first, with how many items each holds. Only
    /// the backups' indexes are decrypted. Backups of another vault or that cannot be read
    /// are left out.
    /// </summary>
    public IReadOnlyList<(VaultBackupFile File, int ItemCount)> DescribeBackups()
    {
        VaultSession current = RequireSession();
        Key key = current.VaultKey();
        List<(VaultBackupFile, int)> backups = [];

        foreach (VaultBackupFile file in storage.ListBackups())
        {
            try
            {
                VaultDocument backup = VaultDocument.Read(storage.ReadBackup(file.Name));

                if (backup.Header.VaultId == current.VaultId)
                    backups.Add((file, VaultSession.ReadIndex(backup, key).Count));
            }
            catch (VaultFormatException)
            {
                // A damaged backup is not offered.
            }
        }

        return backups;
    }

    /// <summary>
    /// Puts a backup's items back. The vault keeps today's master password and recovery
    /// key, and the restored version is saved as the newest, so it is not reported as an
    /// older copy.
    /// </summary>
    public void Restore(string backupName)
    {
        VaultSession current = RequireSession();
        VaultDocument backup = VaultDocument.Read(storage.ReadBackup(backupName));
        current.RestoreFrom(backup);
        Persist();
    }

    public void Dispose()
    {
        Lock();
    }
    #endregion

    #region Internal Methods
    internal VaultSession RequireSession()
    {
        if (session == null || !session.IsOpen)
            throw new InvalidOperationException("The vault is locked.");

        return session;
    }

    internal void MarkUnsaved(Guid attachmentId)
    {
        unsavedAttachments.Add(attachmentId);
    }

    internal void Persist()
    {
        VaultSession current = RequireSession();
        ulong previous = current.Generation;
        VaultState? state = ReadState();

        if (state != null && state.VaultId == current.VaultId)
            current.RaiseGeneration(state.HighestGeneration);

        byte[] bytes = current.Serialize(timeProvider.GetUtcNow());
        storage.WriteVault(bytes, BackupName(previous));
        SaveState((state != null && state.VaultId == current.VaultId ? state : new VaultState { VaultId = current.VaultId }) with { HighestGeneration = current.Generation, FailedAttempts = 0, LastFailureAt = null });
        RotateBackups(current);
    }
    #endregion

    #region Private Methods
    private VaultUnlockResult Unlock(Func<VaultDocument, VaultSession> open)
    {
        byte[]? bytes = storage.ReadVault();

        if (bytes == null)
            return VaultUnlockResult.Of(VaultUnlockOutcome.NoVault);

        TimeSpan wait = WaitBeforeNextTry();

        if (wait > TimeSpan.Zero)
            return new VaultUnlockResult(VaultUnlockOutcome.TooSoon, VaultNotice.None, wait, null);

        VaultDocument document;

        try
        {
            // Layout and header limits are checked here, before any key derivation.
            document = VaultDocument.Read(bytes);
        }
        catch (VaultFormatException exception)
        {
            return new VaultUnlockResult(VaultUnlockOutcome.Refused, VaultNotice.None, TimeSpan.Zero, exception.Error);
        }

        VaultState? state = ReadState();
        VaultNotice notice = state == null ? VaultNotice.StateMissing : VaultNotice.None;

        try
        {
            Replace(open(document));
        }
        catch (VaultFormatException exception) when (exception.Error == VaultFormatError.WrongPassword)
        {
            VaultState failed = (state ?? new VaultState { VaultId = document.Header.VaultId, HighestGeneration = document.Generation }) with { FailedAttempts = (state?.FailedAttempts ?? 0) + 1, LastFailureAt = timeProvider.GetUtcNow() };
            SaveState(failed);
            return new VaultUnlockResult(VaultUnlockOutcome.WrongPassword, notice, DelayAfter(failed.FailedAttempts), VaultFormatError.WrongPassword);
        }
        catch (VaultFormatException exception)
        {
            return new VaultUnlockResult(VaultUnlockOutcome.Refused, notice, TimeSpan.Zero, exception.Error);
        }

        if (state != null && state.VaultId == document.Header.VaultId && document.Generation < state.HighestGeneration)
            notice = VaultNotice.OlderThanLastSeen;

        ulong highest = state != null && state.VaultId == document.Header.VaultId ? Math.Max(state.HighestGeneration, document.Generation) : document.Generation;
        SaveState(new VaultState { VaultId = document.Header.VaultId, HighestGeneration = notice == VaultNotice.OlderThanLastSeen ? document.Generation : highest, FailedAttempts = 0 });
        return new VaultUnlockResult(VaultUnlockOutcome.Unlocked, notice, TimeSpan.Zero, null);
    }

    private void Replace(VaultSession next)
    {
        session?.Dispose();
        session = next;
        unsavedAttachments.Clear();
        openedWithRecoveryKey = false;
    }

    /// <summary>
    /// Keeps the ten newest backups, then deletes every attachment file that neither the
    /// vault nor a kept backup refers to. A backup that cannot be read keeps everything,
    /// since what it refers to is unknown.
    /// </summary>
    private void RotateBackups(VaultSession current)
    {
        IReadOnlyList<VaultBackupFile> backups = storage.ListBackups();

        foreach (VaultBackupFile old in backups.Skip(KeptBackups))
            storage.DeleteBackup(old.Name);

        HashSet<Guid> inUse = current.AttachmentIds();
        inUse.UnionWith(unsavedAttachments);
        Key key = current.VaultKey();

        foreach (VaultBackupFile kept in backups.Take(KeptBackups))
        {
            try
            {
                VaultDocument backup = VaultDocument.Read(storage.ReadBackup(kept.Name));

                if (backup.Header.VaultId != current.VaultId)
                    continue;

                inUse.UnionWith(VaultSession.ReadIndex(backup, key).SelectMany(entry => entry.AttachmentIds));
            }
            catch (VaultFormatException)
            {
                return;
            }
        }

        foreach (Guid attachment in storage.ListAttachments())
        {
            if (!inUse.Contains(attachment))
                storage.DeleteAttachment(attachment);
        }
    }

    /// <summary>
    /// A state file that cannot be read is left as it is and never written over: wrong
    /// passwords are counted from zero and an older copy of the vault cannot be noticed
    /// until the person deals with the file, which <see cref="StateUnreadable"/> reports.
    /// </summary>
    private VaultState? ReadState()
    {
        byte[]? bytes = storage.ReadState();

        if (bytes == null)
            return null;

        VaultState? state = DataFileReader.Read(VaultDataFormats.State, bytes).Value;
        StateUnreadable = state == null;
        return state;
    }

    private void SaveState(VaultState state)
    {
        if (StateUnreadable)
            return;

        storage.WriteState(DataFileReader.Write(VaultDataFormats.State, state));
    }
    #endregion

    #region Static Methods
    public static TimeSpan DelayAfter(int failedAttempts)
    {
        if (failedAttempts <= 0)
            return TimeSpan.Zero;

        double seconds = Math.Pow(2, Math.Min(failedAttempts - 1, 16));
        TimeSpan delay = TimeSpan.FromSeconds(seconds);
        return delay > longestWait ? longestWait : delay;
    }

    public static string BackupName(ulong generation)
    {
        return BackupPrefix + generation.ToString("D20", CultureInfo.InvariantCulture) + BackupExtension;
    }

    /// <summary>
    /// True for a name <see cref="BackupName"/> makes; anything else in the backups folder
    /// is not Bastion's and is left alone.
    /// </summary>
    public static bool IsBackupName(string name)
    {
        return name.Length == BackupPrefix.Length + 20 + BackupExtension.Length
            && name.StartsWith(BackupPrefix, StringComparison.Ordinal)
            && name.EndsWith(BackupExtension, StringComparison.Ordinal)
            && name.AsSpan(BackupPrefix.Length, 20).IndexOfAnyExceptInRange('0', '9') < 0;
    }

    private static KdfParameters MaxOf(KdfParameters first, KdfParameters second)
    {
        return new KdfParameters(Math.Max(first.MemoryKiB, second.MemoryKiB), Math.Max(first.Passes, second.Passes));
    }
    #endregion
}
