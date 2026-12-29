using System.Security.Cryptography;
using Bastion.Tests.Fixtures;
using Bastion.Vault.Crypto;
using Bastion.Vault.Enums;
using Bastion.Vault.Interfaces;
using Bastion.Vault.Model;
using Bastion.Vault.Services;
using Bastion.Windows.Secrets;
using Bastion.Windows.UserFiles;
using Microsoft.Win32.SafeHandles;

namespace Bastion.Tests.Windows;

/// <summary>
/// The vault's real files in a test folder: atomic saves, kept backups, attachments and
/// protected state, and links planted where the vault keeps its files, which must be
/// neither followed nor changed.
/// </summary>
public sealed class VaultFilesOnDiskTests : IDisposable
{
    #region Constants
    private const string Password = "correct horse battery staple";
    #endregion

    #region Fields
    private readonly TemporaryFolder folder = new TemporaryFolder();
    private readonly string vaultFolder;
    private readonly WindowsVaultStorage storage;
    #endregion

    public VaultFilesOnDiskTests()
    {
        vaultFolder = folder.PathOf(@"profile\AppData\Local\Bastion\Vault");
        storage = new WindowsVaultStorage(new CurrentUserRights(), vaultFolder);
    }

    #region Public Methods
    [Fact]
    public async Task AVaultSavedToDiskOpensAgainWithItsBackupsAndAttachmentsAsync()
    {
        Assert.Null(storage.ReadVault());
        Assert.False(Directory.Exists(vaultFolder), "Looking for a vault created its folder.");
        Assert.Empty(storage.ListBackups());

        Guid itemId;
        byte[] contents = RandomNumberGenerator.GetBytes(300_000);

        using (VaultStore store = NewStore())
        {
            store.Create(Password);
            VaultAttachment attachment = await store.AddAttachmentAsync(new MemoryStream(contents), "key.pfx", TestContext.Current.CancellationToken);
            using VaultItem item = new VaultItem { Id = Guid.NewGuid(), Type = VaultItemType.File, Title = "Signing key" };
            item.Attachments.Add(attachment);
            itemId = store.Save(item).Id;
        }

        Assert.True(File.Exists(Path.Join(vaultFolder, "vault.bastion")));
        Assert.Single(storage.ListBackups());
        Assert.Single(storage.ListAttachments());
        Assert.Empty(Directory.GetFiles(vaultFolder, "*.partial", SearchOption.AllDirectories));

        using VaultStore reopened = NewStore();
        Assert.Equal(VaultUnlockOutcome.Unlocked, reopened.Unlock(Password).Outcome);
        using VaultItem opened = reopened.Open(itemId);
        MemoryStream back = new MemoryStream();
        await reopened.ReadAttachmentAsync(Assert.Single(opened.Attachments).Id, back, TestContext.Current.CancellationToken);
        Assert.Equal(contents, back.ToArray());
    }

    [Fact]
    public void TheStateIsProtectedForThisWindowsUserAndAChangedCopyReadsAsMissing()
    {
        storage.WriteState([1, 2, 3, 4]);
        string path = Path.Join(vaultFolder, "state.dat");
        byte[] onDisk = File.ReadAllBytes(path);

        Assert.Equal([1, 2, 3, 4], storage.ReadState());
        Assert.False(onDisk.AsSpan().IndexOf(new byte[] { 1, 2, 3, 4 }) >= 0);

        onDisk[^1] ^= 0xFF;
        File.WriteAllBytes(path, onDisk);
        Assert.Null(storage.ReadState());

        storage.WriteSettings([9]);
        Assert.Equal([9], storage.ReadSettings());
    }

    [Fact]
    public void ABackupsFolderThatIsALinkIsRefusedAndItsTargetIsNotTouched()
    {
        using (VaultStore store = NewStore())
            store.Create(Password);

        string elsewhere = folder.CreateFolder("elsewhere");
        string bait = folder.WriteText(@"elsewhere\vault-00000000000000000001.bastion", "not a backup");
        Directory.Delete(Path.Join(vaultFolder, "backups"), true);
        folder.CreateJunction(@"profile\AppData\Local\Bastion\Vault\backups", elsewhere);

        Assert.Throws<UnsafeFileException>(() => storage.ListBackups());
        Assert.Throws<UnsafeFileException>(() => storage.WriteVault([1, 2, 3], "vault-00000000000000000009.bastion"));
        Assert.Throws<UnsafeFileException>(() => storage.DeleteBackup("vault-00000000000000000001.bastion"));

        Assert.Equal("not a backup", File.ReadAllText(bait));
        Assert.Single(Directory.GetFiles(elsewhere));
    }

    [Fact]
    public void ALinkInsideTheBackupsFolderIsNotListedReadOrDeleted()
    {
        using (VaultStore store = NewStore())
            store.Create(Password);

        string target = folder.CreateFolder("target");
        folder.WriteText(@"target\keep.txt", "keep me");
        string backups = Path.Join(vaultFolder, "backups");
        folder.CreateJunction(@"profile\AppData\Local\Bastion\Vault\backups\vault-00000000000000000007.bastion", target);
        string? fileLink = TryCreateFileLink(Path.Join(backups, "vault-00000000000000000008.bastion"), Path.Join(target, "keep.txt"));

        Assert.Empty(storage.ListBackups());
        Assert.ThrowsAny<IOException>(() => storage.ReadBackup("vault-00000000000000000007.bastion"));
        Assert.ThrowsAny<IOException>(() => storage.DeleteBackup("vault-00000000000000000007.bastion"));

        if (fileLink != null)
        {
            Assert.Throws<UnsafeFileException>(() => storage.ReadBackup("vault-00000000000000000008.bastion"));
            Assert.Throws<UnsafeFileException>(() => storage.DeleteBackup("vault-00000000000000000008.bastion"));
            Assert.True(File.Exists(fileLink));
        }

        Assert.Equal("keep me", File.ReadAllText(Path.Join(target, "keep.txt")));
        Assert.True(Directory.Exists(Path.Join(backups, "vault-00000000000000000007.bastion")));
    }

    [Fact]
    public void AVaultFolderThatLeadsElsewhereIsRefused()
    {
        string elsewhere = folder.CreateFolder("elsewhere-vault");
        folder.CreateFolder(@"profile\AppData\Local\Bastion");
        folder.CreateJunction(@"profile\AppData\Local\Bastion\Vault", elsewhere);

        using VaultStore store = NewStore();

        Assert.Throws<UnsafeFileException>(() => store.Create(Password));
        Assert.Empty(Directory.GetFileSystemEntries(elsewhere));
    }

    [Theory]
    [InlineData(@"..\outside.bin")]
    [InlineData("vault-1.bastion")]
    [InlineData(@"..\..\vault-00000000000000000001.bastion")]
    public void OnlyNamesBastionGaveItsBackupsAreAccepted(string name)
    {

        Assert.Throws<ArgumentException>(() => storage.ReadBackup(name));
        Assert.Throws<ArgumentException>(() => storage.DeleteBackup(name));
    }

    [Fact]
    public void AFileOutsideTheVaultAppearsOnlyWhenCommitted()
    {
        string chosen = folder.PathOf(@"exports\vault-export.bastionx");
        folder.CreateFolder("exports");

        using (IPendingFile abandoned = storage.CreateOutsideFile(chosen))
            abandoned.Stream.Write([1, 2, 3]);

        Assert.Empty(Directory.GetFileSystemEntries(folder.PathOf("exports")));

        File.WriteAllText(chosen, "older export");

        using (IPendingFile pending = storage.CreateOutsideFile(chosen))
        {
            pending.Stream.Write([4, 5, 6]);
            Assert.Equal("older export", File.ReadAllText(chosen));
            pending.Commit();
        }

        Assert.Equal([4, 5, 6], File.ReadAllBytes(chosen));
        Assert.Single(Directory.GetFileSystemEntries(folder.PathOf("exports")));

        using Stream read = storage.OpenOutsideFile(chosen);
        Assert.Equal(3, read.Length);
    }

    [Fact]
    public void ABackupCodesFileIsDeletedOnlyWhereItIs()
    {
        string chosen = folder.WriteText(@"Documents\github-recovery-codes.txt", "4f9k-2m7q");
        string beside = folder.WriteText(@"Documents\notes.txt", "kept");

        Assert.True(storage.DeleteOutsideFile(chosen));
        Assert.False(File.Exists(chosen));
        Assert.False(storage.DeleteOutsideFile(chosen));
        Assert.Equal("kept", File.ReadAllText(beside));
    }

    [Fact]
    public void SafeFilesRefuseLinksAndPathsOutsideTheirFolder()
    {
        string root = SafeUserFiles.EnsureFolder(folder.CreateFolder("root"));
        string outside = folder.WriteText(@"outside\secret.txt", "outside");
        folder.CreateJunction(@"root\inner", Path.GetDirectoryName(outside)!);

        Assert.Throws<UnsafeFileException>(() => SafeUserFiles.OpenRead(Path.Join(root, "inner", "secret.txt"), root));
        Assert.Throws<UnsafeFileException>(() => SafeUserFiles.Delete(Path.Join(root, "inner", "secret.txt"), root));
        Assert.Throws<UnsafeFileException>(() => SafeUserFiles.OpenRead(outside, root));
        Assert.Throws<UnsafeFileException>(() => SafeUserFiles.WriteAll(Path.Join(root, "..", "outside", "new.txt"), root, [1]));
        Assert.Equal("outside", File.ReadAllText(outside));
        Assert.Single(Directory.GetFiles(Path.GetDirectoryName(outside)!));

        Assert.True(SafeUserFiles.IsInside(Path.Join(root, "a.txt"), root));
        Assert.False(SafeUserFiles.IsInside(root + "-sibling", root));
    }

    [Fact]
    public void AnAtomicWriteReplacesTheOldFileAndLeavesNothingHalfWritten()
    {
        string root = SafeUserFiles.EnsureFolder(folder.CreateFolder("atomic"));
        string path = Path.Join(root, "file.dat");

        SafeUserFiles.WriteAll(path, root, [1]);
        SafeUserFiles.WriteAll(path, root, [2, 2]);

        Assert.Equal([2, 2], File.ReadAllBytes(path));
        Assert.Equal([path], Directory.GetFiles(root));
        Assert.True(SafeUserFiles.Delete(path, root));
        Assert.False(SafeUserFiles.Delete(path, root));
    }

    [Fact]
    public void ACreatedFileNeverOpensAnExistingEntryOfThatName()
    {
        string root = SafeUserFiles.EnsureFolder(folder.CreateFolder("create"));
        string existing = folder.WriteText(@"create\taken.bin", "taken");

        Assert.ThrowsAny<IOException>(() => SafeUserFiles.CreateNew(existing, root));
        Assert.Equal("taken", File.ReadAllText(existing));

        using SafeFileHandle handle = SafeUserFiles.CreateNew(Path.Join(root, "fresh.bin"), root);
        Assert.False(handle.IsInvalid);
    }

    public void Dispose()
    {
        ((IDisposable)folder).Dispose();
    }
    #endregion

    #region Private Methods
    private VaultStore NewStore()
    {
        return new VaultStore(storage, TimeProvider.System, () => KdfParameters.Minimum);
    }
    #endregion

    #region Static Methods
    /// <summary>
    /// A symbolic link to a file. Windows lets only administrators, or everyone in
    /// developer mode, make one, so the test checks the link only where it could be made.
    /// </summary>
    private static string? TryCreateFileLink(string link, string target)
    {
        try
        {
            File.CreateSymbolicLink(link, target);
            return link;
        }
        catch (IOException)
        {
            return null;
        }
        catch (UnauthorizedAccessException)
        {
            return null;
        }
    }
    #endregion
}
