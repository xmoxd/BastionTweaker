using System.Security.Cryptography;
using Bastion.Vault.Crypto;
using Bastion.Vault.Enums;
using Bastion.Vault.Format;
using Bastion.Vault.Model;
using NSec.Cryptography;

namespace Bastion.Vault.Services;

/// <summary>
/// The encrypted export: one file with every item and every attached file, protected by a
/// password chosen for the export. Its header has the same limits as a vault's.
///
/// Layout: magic "BSTX", version, Argon2id settings and salt, export id (as in a vault
/// header), the export key wrapped by the password key (72 bytes, bound to the header),
/// a 16-byte nonce prefix, then one <see cref="ChunkedSealStream"/> holding: the item count
/// u32, each item's id and contents, the attachment count u32, and each attachment's id,
/// length u64 and bytes.
///
/// Import reads and authenticates the whole file first, encrypting attachments into new
/// vault files as it goes; only when everything checked out does it replace or merge the
/// items. On any failure the new files are deleted and the vault is as it was.
/// </summary>
public static class VaultExchange
{
    #region Static Fields
    private static readonly byte[] magic = "BSTX"u8.ToArray();
    #endregion

    #region Static Methods
    public static async Task ExportAsync(VaultStore store, Stream destination, ReadOnlyMemory<char> password, CancellationToken cancellationToken)
    {
        VaultSession session = store.RequireSession();

        if (password.Length < VaultLimits.MasterPasswordMinimumLength)
            throw new ArgumentException($"The export password needs at least {VaultLimits.MasterPasswordMinimumLength} characters.", nameof(password));

        VaultHeader header = VaultHeader.CreateNew(session.Kdf);
        byte[] headerBytes = HeaderBytes(header);
        byte[] prefix = VaultCrypto.RandomBytes(ChunkedFormat.PrefixSize);
        using Key exportKey = VaultCrypto.CreateKey();
        byte[] wrapped;

        using (Key passwordKey = VaultCrypto.DeriveFromPassword(password.Span, header.Salt, header.Kdf))
            wrapped = VaultCrypto.WrapKey(passwordKey, exportKey, headerBytes);

        await destination.WriteAsync(headerBytes, cancellationToken);
        await destination.WriteAsync(wrapped, cancellationToken);
        await destination.WriteAsync(prefix, cancellationToken);

        using ChunkedSealStream sealer = new ChunkedSealStream(destination, exportKey, prefix, StreamId(header.VaultId), VaultLimits.AttachmentChunkSize);
        List<VaultAttachment> attachments = [];
        ByteWriter writer = new ByteWriter(4096);

        try
        {
            writer.WriteUInt32((uint)session.Entries.Count);
            sealer.Write(writer.WrittenSpan());
            writer.Clear();

            foreach (VaultIndexEntry entry in session.Entries.ToList())
            {
                using VaultItem item = session.Open(entry.Id);
                attachments.AddRange(item.Attachments);
                ByteWriter contents = new ByteWriter(1024);

                try
                {
                    ItemCodec.Write(item, contents);
                    writer.WriteBytes(item.Id.ToByteArray());
                    writer.WriteBlock(contents.WrittenSpan());
                    sealer.Write(writer.WrittenSpan());
                }
                finally
                {
                    contents.Clear();
                    writer.Clear();
                }
            }

            writer.WriteUInt32((uint)attachments.Count);
            sealer.Write(writer.WrittenSpan());
            writer.Clear();

            foreach (VaultAttachment attachment in attachments)
            {
                writer.WriteBytes(attachment.Id.ToByteArray());
                writer.WriteUInt64((ulong)attachment.Length);
                sealer.Write(writer.WrittenSpan());
                writer.Clear();
                long copied = await store.ReadAttachmentAsync(attachment.Id, sealer, cancellationToken);

                if (copied != attachment.Length)
                    throw new VaultFormatException(VaultFormatError.Damaged);
            }

            sealer.Finish();
        }
        finally
        {
            writer.Clear();
        }
    }

    /// <summary>
    /// Imports an export into the unlocked vault. Returns the number of items imported.
    /// Throws <see cref="VaultFormatException"/> (with WrongPassword for a wrong export
    /// password) and changes nothing when any part of the file does not check out.
    /// </summary>
    public static async Task<int> ImportAsync(VaultStore store, Stream source, ReadOnlyMemory<char> password, VaultImportMode mode, CancellationToken cancellationToken)
    {
        VaultSession session = store.RequireSession();
        byte[] start = new byte[VaultHeader.Size + VaultCrypto.WrappedKeySize + ChunkedFormat.PrefixSize];

        if (await source.ReadAtLeastAsync(start, start.Length, false, cancellationToken) < start.Length)
            throw new VaultFormatException(VaultFormatError.Truncated);

        VaultHeader header = ReadHeader(start);
        byte[] wrapped = start.AsSpan(VaultHeader.Size, VaultCrypto.WrappedKeySize).ToArray();
        byte[] prefix = start.AsSpan(VaultHeader.Size + VaultCrypto.WrappedKeySize).ToArray();
        Key? exportKey;

        using (Key passwordKey = VaultCrypto.DeriveFromPassword(password.Span, header.Salt, header.Kdf))
            exportKey = VaultCrypto.UnwrapKey(passwordKey, wrapped, start.AsSpan(0, VaultHeader.Size));

        if (exportKey == null)
            throw new VaultFormatException(VaultFormatError.WrongPassword);

        List<VaultItem> items = [];
        Dictionary<Guid, VaultAttachment> staged = [];

        try
        {
            using (exportKey)
            using (ChunkedOpenStream opener = new ChunkedOpenStream(source, exportKey, prefix, StreamId(header.VaultId), VaultLimits.AttachmentChunkSize))
            {
                uint itemCount = ReadUInt32(opener);

                if (itemCount > VaultLimits.MaximumItemCount)
                    throw new VaultFormatException(VaultFormatError.SettingsOutOfRange);

                for (uint index = 0; index < itemCount; index++)
                    items.Add(ReadItem(opener));

                uint attachmentCount = ReadUInt32(opener);

                if (attachmentCount > (ulong)VaultLimits.MaximumItemCount * VaultLimits.MaximumAttachmentCount)
                    throw new VaultFormatException(VaultFormatError.SettingsOutOfRange);

                for (uint index = 0; index < attachmentCount; index++)
                {
                    byte[] head = new byte[VaultLimits.IdLength + sizeof(ulong)];
                    opener.ReadExactlyOrFail(head);
                    Guid oldId = new Guid(head.AsSpan(0, VaultLimits.IdLength));
                    ulong length = System.Buffers.Binary.BinaryPrimitives.ReadUInt64LittleEndian(head.AsSpan(VaultLimits.IdLength));

                    if (length > VaultLimits.MaximumAttachmentBytes || staged.ContainsKey(oldId))
                        throw new VaultFormatException(VaultFormatError.Damaged);

                    using ExactLengthStream part = new ExactLengthStream(opener, (long)length);
                    VaultAttachment added = await store.AddAttachmentAsync(part, oldId.ToString("N"), cancellationToken);
                    part.EnsureFullyRead();
                    staged[oldId] = added;
                }

                // The stream must end exactly here; reading past the last chunk checks it.
                if (opener.ReadByte() >= 0)
                    throw new VaultFormatException(VaultFormatError.Damaged);
            }

            foreach (VaultItem item in items)
            {
                for (int index = 0; index < item.Attachments.Count; index++)
                {
                    VaultAttachment reference = item.Attachments[index];

                    if (!staged.TryGetValue(reference.Id, out VaultAttachment? replacement) || replacement.Length != reference.Length)
                        throw new VaultFormatException(VaultFormatError.Damaged);

                    item.Attachments[index] = reference with { Id = replacement.Id };
                }
            }
        }
        catch
        {
            foreach (VaultAttachment attachment in staged.Values)
                store.Storage.DeleteAttachment(attachment.Id);

            foreach (VaultItem item in items)
                item.Dispose();

            throw;
        }

        // Everything checked out; only now does the vault change.
        try
        {
            if (mode == VaultImportMode.Replace)
                session.Clear();

            foreach (VaultItem item in items)
            {
                if (session.Entry(item.Id) != null)
                    item.Id = Guid.NewGuid();

                session.Save(item, item.UpdatedAt);
            }

            store.Persist();
            return items.Count;
        }
        finally
        {
            foreach (VaultItem item in items)
                item.Dispose();
        }
    }

    private static VaultItem ReadItem(ChunkedOpenStream opener)
    {
        byte[] head = new byte[VaultLimits.IdLength + sizeof(uint)];
        opener.ReadExactlyOrFail(head);
        Guid id = new Guid(head.AsSpan(0, VaultLimits.IdLength));
        uint length = System.Buffers.Binary.BinaryPrimitives.ReadUInt32LittleEndian(head.AsSpan(VaultLimits.IdLength));

        if (length > VaultLimits.MaximumItemBytes)
            throw new VaultFormatException(VaultFormatError.SettingsOutOfRange);

        byte[] contents = GC.AllocateArray<byte>((int)length, pinned: true);

        try
        {
            opener.ReadExactlyOrFail(contents);
            return ItemCodec.Read(id, contents);
        }
        finally
        {
            CryptographicOperations.ZeroMemory(contents);
        }
    }

    private static uint ReadUInt32(ChunkedOpenStream opener)
    {
        byte[] bytes = new byte[sizeof(uint)];
        opener.ReadExactlyOrFail(bytes);
        return System.Buffers.Binary.BinaryPrimitives.ReadUInt32LittleEndian(bytes);
    }

    private static byte[] HeaderBytes(VaultHeader header)
    {
        ByteWriter writer = new ByteWriter(VaultHeader.Size);
        header.Write(writer, magic);
        return writer.ToArray();
    }

    /// <summary>
    /// The export's header, checked against the same limits as a vault's before Argon2id.
    /// </summary>
    public static VaultHeader ReadHeader(ReadOnlySpan<byte> bytes)
    {
        ByteReader reader = new ByteReader(bytes);
        return VaultHeader.Read(ref reader, magic);
    }

    private static byte[] StreamId(Guid exportId)
    {
        return [.. magic, .. exportId.ToByteArray()];
    }
    #endregion
}

/// <summary>
/// Reads exactly a given number of bytes from another stream, no more.
/// </summary>
internal sealed class ExactLengthStream : Stream
{
    #region Fields
    private readonly Stream inner;
    private long remaining;
    #endregion

    #region Properties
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
            throw new NotSupportedException();
        }
    }

    public override long Position
    {
        get
        {
            throw new NotSupportedException();
        }
        set
        {
            throw new NotSupportedException();
        }
    }
    #endregion

    public ExactLengthStream(Stream inner, long length)
    {
        this.inner = inner;
        remaining = length;
    }

    #region Public Methods
    public void EnsureFullyRead()
    {
        if (remaining != 0)
            throw new VaultFormatException(VaultFormatError.Truncated);
    }
    #endregion

    #region Override Methods
    public override int Read(byte[] buffer, int offset, int count)
    {
        return Read(buffer.AsSpan(offset, count));
    }

    public override int Read(Span<byte> buffer)
    {
        if (remaining == 0)
            return 0;

        int count = inner.Read(buffer[..(int)Math.Min(buffer.Length, remaining)]);

        if (count == 0)
            throw new VaultFormatException(VaultFormatError.Truncated);

        remaining -= count;
        return count;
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
    #endregion
}
