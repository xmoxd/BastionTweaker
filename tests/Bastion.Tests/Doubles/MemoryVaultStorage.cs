using Bastion.Vault.Interfaces;
using Bastion.Vault.Model;

namespace Bastion.Tests.Doubles;

/// <summary>
/// A vault's files in memory, so tests can read, change and count them.
/// </summary>
public sealed class MemoryVaultStorage : IVaultStorage
{
    #region Properties
    public string Folder
    {
        get
        {
            return @"C:\Users\alex\AppData\Local\Bastion\Vault";
        }
    }

    public byte[]? Vault { get; set; }

    public Dictionary<string, byte[]> BackupFiles { get; } = new Dictionary<string, byte[]>(StringComparer.Ordinal);

    public Dictionary<Guid, byte[]> Attachments { get; } = [];

    public byte[]? State { get; set; }

    public byte[]? Settings { get; set; }

    public Dictionary<string, byte[]> OutsideFiles { get; } = new Dictionary<string, byte[]>(StringComparer.OrdinalIgnoreCase);

    public int VaultWrites { get; private set; }

    /// <summary>
    /// When set, reading the vault throws this, as a missing native library would.
    /// </summary>
    public Exception? ReadFailure { get; set; }
    #endregion

    #region Public Methods
    public byte[]? ReadVault()
    {
        if (ReadFailure != null)
            throw ReadFailure;

        return Vault?.ToArray();
    }

    public void WriteVault(byte[] contents, string backupName)
    {
        if (Vault != null)
            BackupFiles[backupName] = Vault;

        Vault = contents.ToArray();
        VaultWrites++;
    }

    public IReadOnlyList<VaultBackupFile> ListBackups()
    {
        return [.. BackupFiles.OrderByDescending(pair => pair.Key, StringComparer.Ordinal).Select(pair => new VaultBackupFile(pair.Key, DateTimeOffset.UnixEpoch, pair.Value.Length))];
    }

    public byte[] ReadBackup(string name)
    {
        return BackupFiles[name].ToArray();
    }

    public void DeleteBackup(string name)
    {
        BackupFiles.Remove(name);
    }

    public Stream CreateAttachment(Guid id)
    {
        if (Attachments.ContainsKey(id))
            throw new IOException("The attachment exists.");

        return new CommitStream(bytes => Attachments[id] = bytes);
    }

    public Stream OpenAttachment(Guid id)
    {
        return new MemoryStream(Attachments[id], false);
    }

    public bool AttachmentExists(Guid id)
    {
        return Attachments.ContainsKey(id);
    }

    public void DeleteAttachment(Guid id)
    {
        Attachments.Remove(id);
    }

    public IReadOnlyList<Guid> ListAttachments()
    {
        return [.. Attachments.Keys];
    }

    public byte[]? ReadState()
    {
        return State?.ToArray();
    }

    public void WriteState(byte[] contents)
    {
        State = contents.ToArray();
    }

    public byte[]? ReadSettings()
    {
        return Settings?.ToArray();
    }

    public void WriteSettings(byte[] contents)
    {
        Settings = contents.ToArray();
    }

    public IPendingFile CreateOutsideFile(string path)
    {
        return new PendingMemoryFile(bytes => OutsideFiles[path] = bytes);
    }

    public Stream OpenOutsideFile(string path)
    {
        return new MemoryStream(OutsideFiles[path], false);
    }

    public bool DeleteOutsideFile(string path)
    {
        return OutsideFiles.Remove(path);
    }
    #endregion

    /// <summary>
    /// A memory stream that hands its bytes over when it is closed.
    /// </summary>
    private sealed class PendingMemoryFile : IPendingFile
    {
        private readonly Action<byte[]> commit;
        private readonly MemoryStream contents = new MemoryStream();

        public PendingMemoryFile(Action<byte[]> commit)
        {
            this.commit = commit;
        }

        public Stream Stream
        {
            get
            {
                return contents;
            }
        }

        public void Commit()
        {
            commit(contents.ToArray());
        }

        public void Dispose()
        {
            contents.Dispose();
        }
    }

    private sealed class CommitStream : MemoryStream
    {
        private readonly Action<byte[]> commit;

        public CommitStream(Action<byte[]> commit)
        {
            this.commit = commit;
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing)
                commit(ToArray());

            base.Dispose(disposing);
        }
    }
}
