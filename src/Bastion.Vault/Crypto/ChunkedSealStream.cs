using System.Buffers.Binary;
using System.Security.Cryptography;
using NSec.Cryptography;

namespace Bastion.Vault.Crypto;

/// <summary>
/// Encrypts a stream in 64 KiB chunks as the published STREAM construction does (Hoang,
/// Reyhanitabar, Rogaway and Vizár, 2015), so a large file never sits whole in memory.
/// Each chunk is XChaCha20-Poly1305 with the nonce prefix ‖ chunk counter and associated
/// data of the stream id, the counter and a last-chunk flag: chunks cannot be reordered,
/// dropped, repeated or cut off without the reader noticing.
///
/// Write data in, then call <see cref="Finish"/> once; it writes the last chunk, which may
/// be empty.
/// </summary>
public sealed class ChunkedSealStream : Stream
{
    #region Fields
    private readonly Stream output;
    private readonly Key key;
    private readonly byte[] prefix;
    private readonly byte[] streamId;
    private readonly byte[] pending;
    private readonly byte[] cipher;
    private int filled;
    private ulong counter;
    private bool finished;
    private long written;
    #endregion

    #region Properties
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
            return !finished;
        }
    }

    public override long Length
    {
        get
        {
            return written;
        }
    }

    public override long Position
    {
        get
        {
            return written;
        }
        set
        {
            throw new NotSupportedException();
        }
    }
    #endregion

    /// <summary>
    /// <paramref name="key"/> stays owned by the caller. <paramref name="prefix"/> is the
    /// random 16-byte nonce prefix written in the file's header.
    /// </summary>
    public ChunkedSealStream(Stream output, Key key, ReadOnlySpan<byte> prefix, ReadOnlySpan<byte> streamId, int chunkSize)
    {
        if (prefix.Length != ChunkedFormat.PrefixSize)
            throw new ArgumentException("The nonce prefix is 16 bytes.", nameof(prefix));

        this.output = output;
        this.key = key;
        this.prefix = prefix.ToArray();
        this.streamId = streamId.ToArray();
        pending = GC.AllocateArray<byte>(chunkSize, pinned: true);
        cipher = new byte[chunkSize + VaultCrypto.TagSize];
    }

    #region Public Methods
    public void Finish()
    {
        if (finished)
            return;

        EmitChunk(true);
        finished = true;
        output.Flush();
    }
    #endregion

    #region Override Methods
    public override void Write(byte[] buffer, int offset, int count)
    {
        Write(buffer.AsSpan(offset, count));
    }

    public override void Write(ReadOnlySpan<byte> buffer)
    {
        ObjectDisposedException.ThrowIf(finished, this);
        ReadOnlySpan<byte> data = buffer;

        while (data.Length > 0)
        {
            // A full buffer is written only once more data arrives, so the last chunk is
            // always the one Finish writes.
            if (filled == pending.Length)
                EmitChunk(false);

            int take = Math.Min(pending.Length - filled, data.Length);
            data[..take].CopyTo(pending.AsSpan(filled));
            filled += take;
            written += take;
            data = data[take..];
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

    protected override void Dispose(bool disposing)
    {
        CryptographicOperations.ZeroMemory(pending);
        base.Dispose(disposing);
    }
    #endregion

    #region Private Methods
    private void EmitChunk(bool last)
    {
        Span<byte> nonce = stackalloc byte[VaultCrypto.NonceSize];
        byte[] associated = ChunkedFormat.ChunkData(streamId, counter, last);
        ChunkedFormat.ChunkNonce(prefix, counter, nonce);
        int length = filled + VaultCrypto.TagSize;
        VaultCrypto.Aead.Encrypt(key, nonce, associated, pending.AsSpan(0, filled), cipher.AsSpan(0, length));
        output.Write(cipher, 0, length);
        CryptographicOperations.ZeroMemory(pending.AsSpan(0, filled));
        filled = 0;
        counter++;
    }
    #endregion
}

/// <summary>
/// The pieces of the chunked layout both directions share.
/// </summary>
public static class ChunkedFormat
{
    #region Constants
    public const int PrefixSize = 16;
    #endregion

    #region Static Methods
    public static void ChunkNonce(ReadOnlySpan<byte> prefix, ulong counter, Span<byte> nonce)
    {
        prefix.CopyTo(nonce);
        BinaryPrimitives.WriteUInt64LittleEndian(nonce[PrefixSize..], counter);
    }

    public static byte[] ChunkData(ReadOnlySpan<byte> streamId, ulong counter, bool last)
    {
        byte[] data = new byte[streamId.Length + sizeof(ulong) + 1];
        streamId.CopyTo(data);
        BinaryPrimitives.WriteUInt64LittleEndian(data.AsSpan(streamId.Length), counter);
        data[^1] = last ? (byte)1 : (byte)0;
        return data;
    }
    #endregion
}
