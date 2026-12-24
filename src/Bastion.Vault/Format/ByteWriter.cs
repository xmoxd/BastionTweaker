using System.Buffers.Binary;

namespace Bastion.Vault.Format;

/// <summary>
/// Writes little-endian fields into a growing buffer. <see cref="Clear"/> zeroes what was
/// written, for buffers that held plaintext.
/// </summary>
public sealed class ByteWriter
{
    #region Fields
    private byte[] buffer;
    private int length;
    #endregion

    #region Properties
    public int Length
    {
        get
        {
            return length;
        }
    }
    #endregion

    public ByteWriter() : this(256)
    {
    }

    public ByteWriter(int capacity)
    {
        buffer = new byte[Math.Max(capacity, 16)];
    }

    #region Public Methods
    public ReadOnlySpan<byte> WrittenSpan()
    {
        return buffer.AsSpan(0, length);
    }

    public byte[] ToArray()
    {
        return buffer.AsSpan(0, length).ToArray();
    }

    public void WriteBytes(ReadOnlySpan<byte> bytes)
    {
        Reserve(bytes.Length);
        bytes.CopyTo(buffer.AsSpan(length));
        length += bytes.Length;
    }

    public void WriteByte(byte value)
    {
        Reserve(1);
        buffer[length++] = value;
    }

    public void WriteUInt16(ushort value)
    {
        Reserve(sizeof(ushort));
        BinaryPrimitives.WriteUInt16LittleEndian(buffer.AsSpan(length), value);
        length += sizeof(ushort);
    }

    public void WriteUInt32(uint value)
    {
        Reserve(sizeof(uint));
        BinaryPrimitives.WriteUInt32LittleEndian(buffer.AsSpan(length), value);
        length += sizeof(uint);
    }

    public void WriteUInt64(ulong value)
    {
        Reserve(sizeof(ulong));
        BinaryPrimitives.WriteUInt64LittleEndian(buffer.AsSpan(length), value);
        length += sizeof(ulong);
    }

    public void WriteInt64(long value)
    {
        Reserve(sizeof(long));
        BinaryPrimitives.WriteInt64LittleEndian(buffer.AsSpan(length), value);
        length += sizeof(long);
    }

    public void WriteBlock(ReadOnlySpan<byte> bytes)
    {
        WriteUInt32((uint)bytes.Length);
        WriteBytes(bytes);
    }

    /// <summary>
    /// Zeroes every byte the buffer has held and empties it.
    /// </summary>
    public void Clear()
    {
        Array.Clear(buffer);
        length = 0;
    }
    #endregion

    #region Private Methods
    private void Reserve(int count)
    {
        if (length + count <= buffer.Length)
            return;

        byte[] larger = new byte[Math.Max(buffer.Length * 2, length + count)];
        buffer.AsSpan(0, length).CopyTo(larger);
        Array.Clear(buffer);
        buffer = larger;
    }
    #endregion
}
