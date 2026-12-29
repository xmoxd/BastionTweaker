using System.Text;
using Bastion.Vault.Format;
using Bastion.Vault.Interfaces;
using Bastion.Vault.Model;
using Bastion.Vault.Services;
using Bastion.Windows.Storage;
using Bastion.Windows.UserFiles;
using Microsoft.Win32.SafeHandles;

namespace Bastion.Windows.Secrets;

/// <summary>
/// The desktop user's vault folder, %LOCALAPPDATA%\Bastion\Vault in that person's own
/// profile. Every operation runs with that person's rights, never Bastion's administrator
/// rights; every open refuses links; and every final path must be inside the folder (or
/// the folder the person picked, for exports) before anything is read, written or deleted.
///
/// Layout: vault.bastion, backups\vault-{generation}.bastion, attachments\{id}.bin, and
/// state.dat and settings.dat protected with Windows data protection for that person.
/// </summary>
public sealed class WindowsVaultStorage : IVaultStorage
{
    #region Constants
    private const string VaultFileName = "vault.bastion";
    private const string BackupsFolderName = "backups";
    private const string AttachmentsFolderName = "attachments";
    private const string StateFileName = "state.dat";
    private const string SettingsFileName = "settings.dat";
    private const string AttachmentExtension = ".bin";
    private const string PartialExtension = ".partial";
    private const int SmallFileLimit = 1024 * 1024;
    private const int StreamBufferSize = 64 * 1024;
    #endregion

    #region Static Fields
    private static readonly byte[] statePurpose = Encoding.UTF8.GetBytes("Bastion vault state");
    private static readonly byte[] settingsPurpose = Encoding.UTF8.GetBytes("Bastion vault settings");
    #endregion

    #region Fields
    private readonly IDesktopUserRights rights;
    private readonly Lazy<string> folder;
    #endregion

    public WindowsVaultStorage(IDesktopUserRights rights)
    {
        this.rights = rights;
        folder = new Lazy<string>(() => Path.Join(rights.KnownFolder(KnownFolders.LocalAppData), "Bastion", "Vault"));
    }

    public WindowsVaultStorage(IDesktopUserRights rights, string folder)
    {
        this.rights = rights;
        this.folder = new Lazy<string>(() => Path.GetFullPath(folder));
    }

    #region Properties
    public string Folder
    {
        get
        {
            return folder.Value;
        }
    }

    private string VaultPath
    {
        get
        {
            return Path.Join(Folder, VaultFileName);
        }
    }

    private string BackupsFolder
    {
        get
        {
            return Path.Join(Folder, BackupsFolderName);
        }
    }

    private string AttachmentsFolder
    {
        get
        {
            return Path.Join(Folder, AttachmentsFolderName);
        }
    }
    #endregion

    #region Public Methods
    public byte[]? ReadVault()
    {
        return rights.Run(() =>
        {
            string? root = ExistingRoot();
            return root != null && SafeUserFiles.IsFile(VaultPath, root) ? SafeUserFiles.ReadAll(VaultPath, root, VaultLimits.MaximumVaultBytes) : null;
        });
    }

    public void WriteVault(byte[] contents, string backupName)
    {
        RequireBackupName(backupName);

        rights.Run(() =>
        {
            string root = SafeUserFiles.EnsureFolder(Folder);
            string backups = SafeUserFiles.EnsureFolder(BackupsFolder);
            RemovePartialFiles(root, root);

            // The current file is copied into the backups folder before the new one takes
            // its name, so at every moment there is one whole vault file.
            if (SafeUserFiles.IsFile(VaultPath, root))
            {
                byte[] previous = SafeUserFiles.ReadAll(VaultPath, root, VaultLimits.MaximumVaultBytes);
                SafeUserFiles.WriteAll(Path.Join(backups, backupName), backups, previous);
            }

            SafeUserFiles.WriteAll(VaultPath, root, contents);
        });
    }

    public IReadOnlyList<VaultBackupFile> ListBackups()
    {
        return rights.Run<IReadOnlyList<VaultBackupFile>>(() =>
        {
            if (ExistingRoot() == null)
                return [];

            string backups = SafeUserFiles.EnsureFolder(BackupsFolder);
            List<VaultBackupFile> files = [];

            foreach (NativeDirectoryEntry entry in SafeUserFiles.List(backups, backups))
            {
                if (entry.IsReparsePoint || entry.IsDirectory || !VaultStore.IsBackupName(entry.Name))
                    continue;

                files.Add(new VaultBackupFile(entry.Name, DateTimeOffset.FromFileTime(entry.LastWriteFileTime), entry.LogicalSize));
            }

            return [.. files.OrderByDescending(file => file.Name, StringComparer.Ordinal)];
        });
    }

    public byte[] ReadBackup(string name)
    {
        RequireBackupName(name);

        return rights.Run(() =>
        {
            SafeUserFiles.EnsureFolder(Folder);
            string backups = SafeUserFiles.EnsureFolder(BackupsFolder);
            return SafeUserFiles.ReadAll(Path.Join(backups, name), backups, VaultLimits.MaximumVaultBytes);
        });
    }

    public void DeleteBackup(string name)
    {
        RequireBackupName(name);

        rights.Run(() =>
        {
            SafeUserFiles.EnsureFolder(Folder);
            string backups = SafeUserFiles.EnsureFolder(BackupsFolder);
            SafeUserFiles.Delete(Path.Join(backups, name), backups);
        });
    }

    public Stream CreateAttachment(Guid id)
    {
        return rights.Run<Stream>(() =>
        {
            string attachments = AttachmentsRoot();
            SafeFileHandle handle = SafeUserFiles.CreateNew(AttachmentPath(attachments, id), attachments);
            return new FileStream(handle, FileAccess.Write, StreamBufferSize);
        });
    }

    public Stream OpenAttachment(Guid id)
    {
        return rights.Run<Stream>(() =>
        {
            string attachments = AttachmentsRoot();
            SafeFileHandle handle = SafeUserFiles.OpenRead(AttachmentPath(attachments, id), attachments);
            return new FileStream(handle, FileAccess.Read, StreamBufferSize);
        });
    }

    public bool AttachmentExists(Guid id)
    {
        return rights.Run(() =>
        {
            string attachments = AttachmentsRoot();
            return SafeUserFiles.IsFile(AttachmentPath(attachments, id), attachments);
        });
    }

    public void DeleteAttachment(Guid id)
    {
        rights.Run(() =>
        {
            string attachments = AttachmentsRoot();
            SafeUserFiles.Delete(AttachmentPath(attachments, id), attachments);
        });
    }

    public IReadOnlyList<Guid> ListAttachments()
    {
        return rights.Run<IReadOnlyList<Guid>>(() =>
        {
            if (ExistingRoot() == null)
                return [];

            string attachments = AttachmentsRoot();
            List<Guid> ids = [];

            foreach (NativeDirectoryEntry entry in SafeUserFiles.List(attachments, attachments))
            {
                if (entry.IsReparsePoint || entry.IsDirectory)
                    continue;

                if (entry.Name.EndsWith(AttachmentExtension, StringComparison.OrdinalIgnoreCase) && Guid.TryParseExact(entry.Name[..^AttachmentExtension.Length], "N", out Guid id))
                    ids.Add(id);
            }

            return ids;
        });
    }

    public byte[]? ReadState()
    {
        return ReadProtected(StateFileName, statePurpose);
    }

    public void WriteState(byte[] contents)
    {
        WriteProtected(StateFileName, statePurpose, contents);
    }

    public byte[]? ReadSettings()
    {
        return ReadProtected(SettingsFileName, settingsPurpose);
    }

    public void WriteSettings(byte[] contents)
    {
        WriteProtected(SettingsFileName, settingsPurpose, contents);
    }

    public IPendingFile CreateOutsideFile(string path)
    {
        return rights.Run<IPendingFile>(() => PendingUserFile.Create(rights, path));
    }

    public Stream OpenOutsideFile(string path)
    {
        return rights.Run<Stream>(() =>
        {
            string full = Path.GetFullPath(path);
            string root = SafeUserFiles.ResolveFolder(Path.GetDirectoryName(full)!);
            SafeFileHandle handle = SafeUserFiles.OpenRead(full, root);
            return new FileStream(handle, FileAccess.Read, StreamBufferSize);
        });
    }

    public bool DeleteOutsideFile(string path)
    {
        return rights.Run(() =>
        {
            string full = Path.GetFullPath(path);
            string root = SafeUserFiles.ResolveFolder(Path.GetDirectoryName(full)!);
            return SafeUserFiles.Delete(full, root);
        });
    }
    #endregion

    #region Private Methods
    /// <summary>
    /// The vault folder's checked final path, or null before the vault was ever created.
    /// Looking does not create anything.
    /// </summary>
    private string? ExistingRoot()
    {
        return Directory.Exists(Folder) ? SafeUserFiles.EnsureFolder(Folder) : null;
    }

    private string AttachmentsRoot()
    {
        SafeUserFiles.EnsureFolder(Folder);
        return SafeUserFiles.EnsureFolder(AttachmentsFolder);
    }

    private byte[]? ReadProtected(string name, byte[] purpose)
    {
        return rights.Run(() =>
        {
            string? root = ExistingRoot();

            if (root == null)
                return null;

            string path = Path.Join(root, name);

            if (!SafeUserFiles.IsFile(path, root))
                return null;

            try
            {
                return UserDataProtection.Unprotect(SafeUserFiles.ReadAll(path, root, SmallFileLimit), purpose);
            }
            catch (IOException)
            {
                return null;
            }
        });
    }

    private void WriteProtected(string name, byte[] purpose, byte[] contents)
    {
        rights.Run(() =>
        {
            string root = SafeUserFiles.EnsureFolder(Folder);
            SafeUserFiles.WriteAll(Path.Join(root, name), root, UserDataProtection.Protect(contents, purpose));
        });
    }
    #endregion

    #region Static Methods
    private static string AttachmentPath(string attachments, Guid id)
    {
        return Path.Join(attachments, id.ToString("N") + AttachmentExtension);
    }

    private static void RequireBackupName(string name)
    {
        if (!VaultStore.IsBackupName(name))
            throw new ArgumentException($"'{name}' is not a backup name Bastion uses.", nameof(name));
    }

    /// <summary>
    /// Leftovers of a write that was cut short. Links are left alone like everything else.
    /// </summary>
    private static void RemovePartialFiles(string folder, string root)
    {
        foreach (NativeDirectoryEntry entry in SafeUserFiles.List(folder, root))
        {
            if (entry.IsReparsePoint || entry.IsDirectory || !entry.Name.EndsWith(PartialExtension, StringComparison.OrdinalIgnoreCase))
                continue;

            try
            {
                SafeUserFiles.Delete(Path.Join(folder, entry.Name), root);
            }
            catch (IOException)
            {
                // Still open elsewhere; the next save tries again.
            }
        }
    }
    #endregion
}
