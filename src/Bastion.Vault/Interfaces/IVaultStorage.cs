using Bastion.Vault.Model;

namespace Bastion.Vault.Interfaces;

/// <summary>
/// Where one Windows user's vault lives. The Windows implementation does every file
/// operation as the signed-in desktop user, never with administrator rights, opens files
/// so links are refused, and checks every final path is inside the vault's folder before
/// it writes or deletes.
/// </summary>
public interface IVaultStorage
{
    public string Folder { get; }

    public byte[]? ReadVault();

    /// <summary>
    /// Replaces the vault file atomically: the new bytes go to a new file, are flushed to
    /// disk, and replace the old file, which is kept in the backups folder under
    /// <paramref name="backupName"/>. Without an old file there is no backup.
    /// </summary>
    public void WriteVault(byte[] contents, string backupName);

    /// <summary>
    /// The kept backups, newest first. Anything in the backups folder that is a link, or
    /// is not a file Bastion named, is left alone and not listed.
    /// </summary>
    public IReadOnlyList<VaultBackupFile> ListBackups();

    public byte[] ReadBackup(string name);

    public void DeleteBackup(string name);

    /// <summary>
    /// A new attachment file, open for writing; it must not exist yet.
    /// </summary>
    public Stream CreateAttachment(Guid id);

    public Stream OpenAttachment(Guid id);

    public bool AttachmentExists(Guid id);

    public void DeleteAttachment(Guid id);

    public IReadOnlyList<Guid> ListAttachments();

    /// <summary>
    /// The vault's local state (the highest generation seen and the wrong-password count),
    /// protected for this Windows user. Null when it is missing or cannot be read.
    /// </summary>
    public byte[]? ReadState();

    public void WriteState(byte[] contents);

    /// <summary>
    /// The vault's settings, protected for this Windows user like the state.
    /// </summary>
    public byte[]? ReadSettings();

    public void WriteSettings(byte[] contents);

    /// <summary>
    /// Writes a file outside the vault folder that the person chose (an export, a saved
    /// recovery key), as the desktop user and refusing links. Nothing appears at
    /// <paramref name="path"/> until <see cref="IPendingFile.Commit"/> is called, so a
    /// failed export never leaves half a file behind.
    /// </summary>
    public IPendingFile CreateOutsideFile(string path);

    public Stream OpenOutsideFile(string path);

    /// <summary>
    /// Deletes a file outside the vault folder that the person chose, as the desktop user
    /// and refusing links. Returns false when it was already gone.
    /// </summary>
    public bool DeleteOutsideFile(string path);
}
