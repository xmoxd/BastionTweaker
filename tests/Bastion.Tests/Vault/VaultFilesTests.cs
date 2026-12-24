using System.Security.Cryptography;
using Bastion.Vault.Crypto;
using Bastion.Vault.Enums;
using Bastion.Vault.Format;
using Bastion.Vault.Model;
using Bastion.Vault.Services;

namespace Bastion.Tests.Vault;

/// <summary>
/// Attachments, backups and the encrypted export: chunked encryption that never holds a
/// whole file, the ten kept backups and the attachments they need, and an import that
/// checks everything before it changes anything.
/// </summary>
public sealed class VaultFilesTests : IDisposable
{
    #region Constants
    private const string ExportPassword = "export password for the test";
    #endregion

    #region Fields
    private readonly VaultFixture vault = new VaultFixture();
    #endregion

    #region Public Methods
    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    [InlineData(65536)]
    [InlineData(65537)]
    [InlineData(3 * 65536)]
    public async Task AnAttachmentComesBackExactlyAsItWentInAsync(int length)
    {
        vault.Create();
        byte[] contents = RandomNumberGenerator.GetBytes(length);

        VaultAttachment attachment = await vault.Store.AddAttachmentAsync(new MemoryStream(contents), @"C:\Users\alex\Documents\deploy-key.pem", TestContext.Current.CancellationToken);
        MemoryStream back = new MemoryStream();
        await vault.Store.ReadAttachmentAsync(attachment.Id, back, TestContext.Current.CancellationToken);

        Assert.Equal("deploy-key.pem", attachment.FileName);
        Assert.Equal(length, attachment.Length);
        Assert.Equal(contents, back.ToArray());
    }

    [Fact]
    public async Task ALargeFileIsEncryptedAndDecryptedWithoutBeingHeldInMemoryAsync()
    {
        vault.Create();
        const long size = 256L * 1024 * 1024;
        const int chunkLimit = 256 * 1024;
        Guid id = Guid.NewGuid();
        string sealedPath = Path.Join(Path.GetTempPath(), "bastion-tests", $"{Guid.NewGuid():N}.bin");
        Directory.CreateDirectory(Path.GetDirectoryName(sealedPath)!);

        try
        {
            using PatternStream source = new PatternStream(size);

            await using (FileStream sealedFile = new FileStream(sealedPath, FileMode.CreateNew))
            await using (WatchedStream watched = new WatchedStream(sealedFile))
            {
                await AttachmentCipher.EncryptAsync(source, watched, vault.Store.Session!, id, TestContext.Current.CancellationToken);
                Assert.True(watched.LargestWrite <= chunkLimit, $"One write held {watched.LargestWrite} bytes.");
            }

            Assert.True(source.LargestRead <= chunkLimit, $"One read asked for {source.LargestRead} bytes.");
            Assert.True(new FileInfo(sealedPath).Length > size);

            using DiscardStream sink = new DiscardStream();

            await using (FileStream sealedFile = new FileStream(sealedPath, FileMode.Open))
            await using (WatchedStream watched = new WatchedStream(sealedFile))
            {
                await AttachmentCipher.DecryptAsync(watched, sink, vault.Store.Session!, id, TestContext.Current.CancellationToken);
                Assert.True(watched.LargestRead <= chunkLimit, $"One read asked for {watched.LargestRead} bytes.");
            }

            Assert.Equal(size, sink.Written);
            Assert.True(sink.LargestWrite <= chunkLimit, $"One write held {sink.LargestWrite} bytes.");
        }
        finally
        {
            File.Delete(sealedPath);
        }
    }

    [Theory]
    [InlineData("flip")]
    [InlineData("cut")]
    [InlineData("drop-last-chunk")]
    [InlineData("swap-chunks")]
    [InlineData("other-attachment")]
    public async Task AChangedAttachmentFileIsRefusedAsync(string change)
    {
        vault.Create();
        byte[] contents = RandomNumberGenerator.GetBytes(3 * 65536 + 100);
        VaultAttachment attachment = await vault.Store.AddAttachmentAsync(new MemoryStream(contents), "big.bin", TestContext.Current.CancellationToken);
        VaultAttachment other = await vault.Store.AddAttachmentAsync(new MemoryStream(contents), "other.bin", TestContext.Current.CancellationToken);
        byte[] file = vault.Storage.Attachments[attachment.Id];
        const int header = 4 + 2 + 16 + 4 + 16 + 72;
        const int chunk = 65536 + 16;

        byte[] changed = change switch
        {
            "flip" => Flip(file, header + chunk + 10),
            "cut" => file[..(file.Length - 5)],
            "drop-last-chunk" => file[..(header + 3 * chunk)],
            "swap-chunks" => [.. file[..header], .. file[(header + chunk)..(header + 2 * chunk)], .. file[header..(header + chunk)], .. file[(header + 2 * chunk)..]],
            _ => vault.Storage.Attachments[other.Id]
        };
        vault.Storage.Attachments[attachment.Id] = changed;

        await Assert.ThrowsAsync<VaultFormatException>(() => vault.Store.ReadAttachmentAsync(attachment.Id, new MemoryStream(), TestContext.Current.CancellationToken));
    }

    [Fact]
    public async Task TenBackupsAreKeptAndEveryOneStillFindsItsAttachmentsAsync()
    {
        vault.Create();
        List<Guid> attachmentIds = [];
        VaultIndexEntry entry = vault.AddPassword("Rotating", "a", "fake-secret-0");

        for (int round = 1; round <= 14; round++)
        {
            VaultAttachment attachment = await vault.Store.AddAttachmentAsync(new MemoryStream([(byte)round, 1, 2, 3]), $"file{round}.txt", TestContext.Current.CancellationToken);
            attachmentIds.Add(attachment.Id);
            using VaultItem item = vault.Store.Open(entry.Id);
            item.Attachments.Clear();
            item.Attachments.Add(attachment);
            vault.Store.Save(item);
        }

        Assert.Equal(VaultStore.KeptBackups, vault.Store.Backups().Count);

        foreach (VaultBackupFile backup in vault.Store.Backups())
        {
            List<VaultIndexEntry> index = VaultSession.ReadIndex(VaultDocument.Read(vault.Storage.ReadBackup(backup.Name)), vault.Store.Session!.VaultKey());
            Assert.All(index.SelectMany(item => item.AttachmentIds), id => Assert.True(vault.Storage.AttachmentExists(id), "A kept backup lost its attachment."));
        }

        // The first rounds' files are in no kept backup any more, so they are gone.
        Assert.False(vault.Storage.AttachmentExists(attachmentIds[0]));
        Assert.True(vault.Storage.AttachmentExists(attachmentIds[^1]));

        string oldest = vault.Store.Backups()[^1].Name;
        vault.Store.Restore(oldest);
        using VaultItem restored = vault.Store.Open(entry.Id);
        VaultAttachment restoredFile = Assert.Single(restored.Attachments);
        MemoryStream back = new MemoryStream();
        await vault.Store.ReadAttachmentAsync(restoredFile.Id, back, TestContext.Current.CancellationToken);
        Assert.Equal(4, back.Length);
    }

    [Fact]
    public void ARestoredBackupKeepsTodaysPasswordAndIsNotReportedAsOlder()
    {
        string recovery = vault.Create();
        vault.AddPassword("Before", "a", "fake-secret-before");
        vault.AddPassword("After", "b", "fake-secret-after");
        // Each save keeps the vault as it was just before it, so the newest backup holds only "Before".
        string backup = vault.Store.Backups()[0].Name;
        const string newPassword = "today's master password";
        Assert.True(vault.Store.ChangePassword(VaultFixture.Password, newPassword));

        vault.Store.Restore(backup);
        vault.Store.Lock();
        VaultUnlockResult result = vault.Store.Unlock(newPassword);

        Assert.Equal(VaultUnlockOutcome.Unlocked, result.Outcome);
        Assert.Equal(VaultNotice.None, result.Notice);
        Assert.Equal(["Before"], vault.Store.Session!.Entries.Select(entry => entry.Title));
        vault.Store.Lock();
        Assert.Equal(VaultUnlockOutcome.Unlocked, vault.Store.UnlockWithRecoveryKey(recovery).Outcome);
    }

    [Fact]
    public async Task AnEncryptedExportIsOneFileWithTheAttachmentsAndImportsIntoAnotherVaultAsync()
    {
        vault.Create();
        VaultIndexEntry entry = vault.AddPassword("Exported", "alex", "fake-secret-export");
        byte[] contents = RandomNumberGenerator.GetBytes(200_000);
        VaultAttachment attachment = await vault.Store.AddAttachmentAsync(new MemoryStream(contents), "cert.pfx", TestContext.Current.CancellationToken);
        using (VaultItem item = vault.Store.Open(entry.Id))
        {
            item.Attachments.Add(attachment);
            vault.Store.Save(item);
        }

        MemoryStream export = new MemoryStream();
        await VaultExchange.ExportAsync(vault.Store, export, ExportPassword.AsMemory(), TestContext.Current.CancellationToken);

        using VaultFixture other = new VaultFixture();
        other.Create();
        int imported = await VaultExchange.ImportAsync(other.Store, new MemoryStream(export.ToArray()), ExportPassword.AsMemory(), VaultImportMode.Merge, TestContext.Current.CancellationToken);

        Assert.Equal(1, imported);
        Assert.False(export.ToArray().AsSpan().IndexOf("fake-secret-export"u8) >= 0);
        VaultIndexEntry copy = Assert.Single(other.Store.Session!.Entries);
        using VaultItem opened = other.Store.Open(copy.Id);
        Assert.Equal("fake-secret-export", opened.Field(VaultFieldNames.Password)!.Value.Reveal());
        MemoryStream back = new MemoryStream();
        await other.Store.ReadAttachmentAsync(Assert.Single(opened.Attachments).Id, back, TestContext.Current.CancellationToken);
        Assert.Equal(contents, back.ToArray());
    }

    [Theory]
    [InlineData("wrong-password")]
    [InlineData("flip-late")]
    [InlineData("cut")]
    [InlineData("huge-memory")]
    public async Task AnImportThatDoesNotCheckOutChangesNothingAsync(string change)
    {
        vault.Create();
        VaultIndexEntry entry = vault.AddPassword("Exported", "alex", "fake-secret-import");
        VaultAttachment attachment = await vault.Store.AddAttachmentAsync(new MemoryStream(RandomNumberGenerator.GetBytes(150_000)), "a.bin", TestContext.Current.CancellationToken);
        using (VaultItem item = vault.Store.Open(entry.Id))
        {
            item.Attachments.Add(attachment);
            vault.Store.Save(item);
        }

        MemoryStream export = new MemoryStream();
        await VaultExchange.ExportAsync(vault.Store, export, ExportPassword.AsMemory(), TestContext.Current.CancellationToken);
        byte[] bytes = export.ToArray();

        using VaultFixture other = new VaultFixture();
        other.Create();
        other.AddPassword("Already here", "b", "fake-secret-here");
        byte[] vaultBefore = other.Storage.Vault!;
        int attachmentsBefore = other.Storage.Attachments.Count;
        string password = change == "wrong-password" ? "not the export password" : ExportPassword;
        byte[] changed = change switch
        {
            "flip-late" => Flip(bytes, bytes.Length - 40),
            "cut" => bytes[..(bytes.Length / 2)],
            "huge-memory" => WithMemory(bytes, uint.MaxValue),
            _ => bytes
        };

        await Assert.ThrowsAsync<VaultFormatException>(() => VaultExchange.ImportAsync(other.Store, new MemoryStream(changed), password.AsMemory(), VaultImportMode.Replace, TestContext.Current.CancellationToken));

        Assert.Equal(vaultBefore, other.Storage.Vault);
        Assert.Equal(attachmentsBefore, other.Storage.Attachments.Count);
        Assert.Equal(["Already here"], other.Store.Session!.Entries.Select(item => item.Title));
    }

    public void Dispose()
    {
        vault.Dispose();
    }
    #endregion

    #region Static Methods
    private static byte[] Flip(byte[] bytes, int position)
    {
        byte[] copy = [.. bytes];
        copy[position] ^= 0x01;
        return copy;
    }

    private static byte[] WithMemory(byte[] bytes, uint memoryKiB)
    {
        byte[] copy = [.. bytes];
        System.Buffers.Binary.BinaryPrimitives.WriteUInt32LittleEndian(copy.AsSpan(10), memoryKiB);
        return copy;
    }
    #endregion

    /// <summary>
    /// A readable stream of a given length that makes its bytes as they are read.
    /// </summary>
    private sealed class PatternStream : Stream
    {
        private readonly long length;
        private long position;

        public PatternStream(long length)
        {
            this.length = length;
        }

        public override bool CanRead
        {
            get
            {
                return true;
            }
        }

        public override bool CanSeek
        {
            get
            {
                return false;
            }
        }

        public override bool CanWrite
        {
            get
            {
                return false;
            }
        }

        public override long Length
        {
            get
            {
                return length;
            }
        }

        public override long Position
        {
            get
            {
                return position;
            }
            set
            {
                throw new NotSupportedException();
            }
        }

        public int LargestRead { get; private set; }

        public override int Read(byte[] buffer, int offset, int count)
        {
            LargestRead = Math.Max(LargestRead, count);
            int take = (int)Math.Min(count, length - position);

            for (int index = 0; index < take; index++)
                buffer[offset + index] = (byte)(position + index);

            position += take;
            return take;
        }

        public override void Flush()
        {
        }

        public override long Seek(long offset, SeekOrigin origin)
        {
            throw new NotSupportedException();
        }

        public override void SetLength(long value)
        {
            throw new NotSupportedException();
        }

        public override void Write(byte[] buffer, int offset, int count)
        {
            throw new NotSupportedException();
        }
    }

    /// <summary>
    /// A writable stream that counts what it is given and keeps none of it.
    /// </summary>
    private sealed class DiscardStream : Stream
    {
        public long Written { get; private set; }

        public override bool CanRead
        {
            get
            {
                return false;
            }
        }

        public override bool CanSeek
        {
            get
            {
                return false;
            }
        }

        public override bool CanWrite
        {
            get
            {
                return true;
            }
        }

        public override long Length
        {
            get
            {
                return Written;
            }
        }

        public override long Position
        {
            get
            {
                return Written;
            }
            set
            {
                throw new NotSupportedException();
            }
        }

        public override void Flush()
        {
        }

        public override int Read(byte[] buffer, int offset, int count)
        {
            throw new NotSupportedException();
        }

        public override long Seek(long offset, SeekOrigin origin)
        {
            throw new NotSupportedException();
        }

        public override void SetLength(long value)
        {
            throw new NotSupportedException();
        }

        public int LargestWrite { get; private set; }

        public override void Write(byte[] buffer, int offset, int count)
        {
            LargestWrite = Math.Max(LargestWrite, count);
            Written += count;
        }
    }

    /// <summary>
    /// Passes reads and writes to another stream and remembers the largest of each.
    /// </summary>
    private sealed class WatchedStream : Stream
    {
        private readonly Stream inner;

        public WatchedStream(Stream inner)
        {
            this.inner = inner;
        }

        public int LargestRead { get; private set; }

        public int LargestWrite { get; private set; }

        public override bool CanRead
        {
            get
            {
                return inner.CanRead;
            }
        }

        public override bool CanSeek
        {
            get
            {
                return false;
            }
        }

        public override bool CanWrite
        {
            get
            {
                return inner.CanWrite;
            }
        }

        public override long Length
        {
            get
            {
                return inner.Length;
            }
        }

        public override long Position
        {
            get
            {
                return inner.Position;
            }
            set
            {
                throw new NotSupportedException();
            }
        }

        public override void Flush()
        {
            inner.Flush();
        }

        public override int Read(byte[] buffer, int offset, int count)
        {
            LargestRead = Math.Max(LargestRead, count);
            return inner.Read(buffer, offset, count);
        }

        public override long Seek(long offset, SeekOrigin origin)
        {
            throw new NotSupportedException();
        }

        public override void SetLength(long value)
        {
            throw new NotSupportedException();
        }

        public override void Write(byte[] buffer, int offset, int count)
        {
            LargestWrite = Math.Max(LargestWrite, count);
            inner.Write(buffer, offset, count);
        }
    }
}
