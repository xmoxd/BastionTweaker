using System.Security.Cryptography;
using Bastion.Vault.Enums;
using Bastion.Vault.Format;
using NSec.Cryptography;

namespace Bastion.Vault.Crypto;

/// <summary>
/// Reads what <see cref="ChunkedSealStream"/> wrote, one chunk at a time. A chunk that fails
/// to authenticate, a stream that ends before its last chunk, or data after the last
/// chunk all throw <see cref="VaultFormatException"/>; nothing from a failed chunk is
/// returned.
/// </summary>
public sealed class ChunkedOpenStream : Stream
{
    #region Fields
    private readonly Stream input;
    private readonly Key key;
    private readonly byte[] prefix;
    private readonly byte[] streamId;
    private readonly byte[] cipher;
    private readonly byte[] plain;
    private int available;
    private int offset;
    private ulong counter;
    private bool ended;
    private long read;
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
            return read;
        }
        set
        {
            throw new NotSupportedException();
        }
    }
    #endregion

    public ChunkedOpenStream(Stream input, Key key, ReadOnlySpan<byte> prefix, ReadOnlySpan<byte> streamId, int chunkSize)
    {
        this.input = input;
        this.key = key;
        this.prefix = prefix.ToArray();
        this.streamId = streamId.ToArray();
        cipher = new byte[chunkSize + VaultCrypto.TagSize];
        plain = GC.AllocateArray<byte>(chunkSize, pinned: true);
    }

    #region Public Methods
    /// <summary>
    /// Reads exactly <paramref name="destination"/>.Length bytes or throws Truncated.
    /// </summary>
    public void ReadExactlyOrFail(Span<byte> destination)
    {
        while (destination.Length > 0)
        {
            int count = Read(destination);

            if (count == 0)
                throw new VaultFormatException(VaultFormatError.Truncated);

            destination = destination[count..];
        }
    }
    #endregion

    #region Override Methods
    public override int Read(byte[] buffer, int offset, int count)
    {
        return Read(buffer.AsSpan(offset, count));
    }

    public override int Read(Span<byte> buffer)
    {
        Span<byte> destination = buffer;
        while (available == offset)
        {
            if (ended)
                return 0;

            NextChunk();
        }

        int take = Math.Min(destination.Length, available - offset);
        plain.AsSpan(offset, take).CopyTo(destination);
        offset += take;
        read += take;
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

    protected override void Dispose(bool disposing)
    {
        CryptographicOperations.ZeroMemory(plain);
        base.Dispose(disposing);
    }
    #endregion

    #region Private Methods
    private void NextChunk()
    {
        int length = FillCipher();

        if (length < VaultCrypto.TagSize)
            throw new VaultFormatException(VaultFormatError.Truncated);

        Span<byte> nonce = stackalloc byte[VaultCrypto.NonceSize];
        ChunkedFormat.ChunkNonce(prefix, counter, nonce);
        int plainLength = length - VaultCrypto.TagSize;
        ReadOnlySpan<byte> sealedChunk = cipher.AsSpan(0, length);

        // A full chunk may be a middle chunk or the last one; only the right flag
        // authenticates, so trying both tells which it is without trusting the file.
        if (length == cipher.Length && VaultCrypto.Aead.Decrypt(key, nonce, ChunkedFormat.ChunkData(streamId, counter, false), sealedChunk, plain.AsSpan(0, plainLength)))
        {
            ended = false;
        }
        else if (VaultCrypto.Aead.Decrypt(key, nonce, ChunkedFormat.ChunkData(streamId, counter, true), sealedChunk, plain.AsSpan(0, plainLength)))
        {
            ended = true;

            if (input.ReadByte() >= 0)
                throw new VaultFormatException(VaultFormatError.Damaged);
        }
        else
        {
            throw new VaultFormatException(length < cipher.Length ? VaultFormatError.Truncated : VaultFormatError.Damaged);
        }

        available = plainLength;
        offset = 0;
        counter++;
    }

    private int FillCipher()
    {
        int total = 0;

        while (total < cipher.Length)
        {
            int count = input.Read(cipher, total, cipher.Length - total);

            if (count == 0)
                break;

            total += count;
        }

        return total;
    }
    #endregion
}
