using Bastion.Vault.Enums;
using Bastion.Vault.Format;
using Bastion.Vault.Services;
using NSec.Cryptography;

namespace Bastion.Vault.Crypto;

/// <summary>
/// An attachment's own encrypted file. Each file has a random 256-bit key, wrapped by the
/// vault key and bound to the vault and attachment ids, and its contents are encrypted
/// in 64 KiB chunks by <see cref="ChunkedSealStream"/>, so a large file is never whole in
/// memory.
///
/// Layout: magic "BSTA", version u16, attachment id 16 bytes, chunk size u32, nonce
/// prefix 16 bytes, the wrapped file key (72 bytes), then the chunks.
/// </summary>
public static class AttachmentCipher
{
    #region Constants
    private const int HeaderSize = 4 + 2 + VaultLimits.IdLength + 4 + ChunkedFormat.PrefixSize + VaultCrypto.WrappedKeySize;
    #endregion

    #region Static Fields
    private static readonly byte[] magic = "BSTA"u8.ToArray();
    private static readonly byte[] fileKeyPurpose = "BSTA file key"u8.ToArray();
    #endregion

    #region Static Methods
    /// <summary>
    /// Encrypts everything <paramref name="source"/> holds into <paramref name="destination"/>
    /// and returns the number of plaintext bytes.
    /// </summary>
    public static async Task<long> EncryptAsync(Stream source, Stream destination, VaultSession session, Guid attachmentId, CancellationToken cancellationToken)
    {
        using Key fileKey = VaultCrypto.CreateKey();
        byte[] prefix = VaultCrypto.RandomBytes(ChunkedFormat.PrefixSize);
        ByteWriter header = new ByteWriter(HeaderSize);
        header.WriteBytes(magic);
        header.WriteUInt16(VaultLimits.FormatVersion);
        header.WriteBytes(attachmentId.ToByteArray());
        header.WriteUInt32(VaultLimits.AttachmentChunkSize);
        header.WriteBytes(prefix);
        header.WriteBytes(VaultCrypto.WrapKey(session.VaultKey(), fileKey, FileKeyData(session.VaultId, attachmentId)));
        await destination.WriteAsync(header.ToArray(), cancellationToken);

        using ChunkedSealStream sealer = new ChunkedSealStream(destination, fileKey, prefix, StreamId(session.VaultId, attachmentId), VaultLimits.AttachmentChunkSize);
        await source.CopyToAsync(sealer, VaultLimits.AttachmentChunkSize, cancellationToken);
        sealer.Finish();

        if (sealer.Length > VaultLimits.MaximumAttachmentBytes)
            throw new InvalidOperationException("The file is too large for the vault.");

        return sealer.Length;
    }

    /// <summary>
    /// Decrypts an attachment file into <paramref name="destination"/>. Anything wrong with
    /// the file throws before the bad chunk's bytes are written.
    /// </summary>
    public static async Task<long> DecryptAsync(Stream source, Stream destination, VaultSession session, Guid attachmentId, CancellationToken cancellationToken)
    {
        byte[] header = new byte[HeaderSize];
        int read = await source.ReadAtLeastAsync(header, HeaderSize, false, cancellationToken);

        if (read < HeaderSize)
            throw new VaultFormatException(VaultFormatError.Truncated);

        (byte[] prefix, byte[] wrapped) = ReadHeader(header, attachmentId);
        using Key fileKey = VaultCrypto.UnwrapKey(session.VaultKey(), wrapped, FileKeyData(session.VaultId, attachmentId)) ?? throw new VaultFormatException(VaultFormatError.Damaged);
        using ChunkedOpenStream opener = new ChunkedOpenStream(source, fileKey, prefix, StreamId(session.VaultId, attachmentId), VaultLimits.AttachmentChunkSize);
        byte[] buffer = GC.AllocateArray<byte>(VaultLimits.AttachmentChunkSize, pinned: true);
        long total = 0;

        try
        {
            while (true)
            {
                int count = opener.Read(buffer);

                if (count == 0)
                    break;

                await destination.WriteAsync(buffer.AsMemory(0, count), cancellationToken);
                total += count;
            }
        }
        finally
        {
            System.Security.Cryptography.CryptographicOperations.ZeroMemory(buffer);
        }

        return total;
    }

    private static (byte[] Prefix, byte[] Wrapped) ReadHeader(ReadOnlySpan<byte> header, Guid attachmentId)
    {
        ByteReader reader = new ByteReader(header);

        if (!reader.ReadBytes(4).SequenceEqual(magic))
            throw new VaultFormatException(VaultFormatError.NotAVault);

        if (reader.ReadUInt16() != VaultLimits.FormatVersion)
            throw new VaultFormatException(VaultFormatError.UnknownVersion);

        if (new Guid(reader.ReadBytes(VaultLimits.IdLength)) != attachmentId)
            throw new VaultFormatException(VaultFormatError.Damaged);

        if (reader.ReadUInt32() != VaultLimits.AttachmentChunkSize)
            throw new VaultFormatException(VaultFormatError.SettingsOutOfRange);

        byte[] prefix = reader.ReadBytes(ChunkedFormat.PrefixSize).ToArray();
        byte[] wrapped = reader.ReadBytes(VaultCrypto.WrappedKeySize).ToArray();
        return (prefix, wrapped);
    }

    private static byte[] FileKeyData(Guid vaultId, Guid attachmentId)
    {
        return [.. fileKeyPurpose, .. vaultId.ToByteArray(), .. attachmentId.ToByteArray()];
    }

    private static byte[] StreamId(Guid vaultId, Guid attachmentId)
    {
        return [.. magic, .. vaultId.ToByteArray(), .. attachmentId.ToByteArray()];
    }
    #endregion
}
