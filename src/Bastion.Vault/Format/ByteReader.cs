using System.Buffers.Binary;
using Bastion.Vault.Enums;

namespace Bastion.Vault.Format;

/// <summary>
/// Reads little-endian fields from a byte span. Reading past the end, or a length larger
/// than the given limit, throws <see cref="VaultFormatException"/> instead of reading
/// anything outside the span.
/// </summary>
public ref struct ByteReader
{
    #region Fields
    private readonly ReadOnlySpan<byte> data;
    private int position;
    #endregion

    #region Properties
    public readonly int Position
    {
        get
        {
            return position;
        }
    }

    public readonly int Remaining
    {
        get
        {
            return data.Length - position;
        }
    }
    #endregion

    public ByteReader(ReadOnlySpan<byte> data)
    {
        this.data = data;
        position = 0;
    }

    #region Public Methods
    public ReadOnlySpan<byte> ReadBytes(int count)
    {
        if (count < 0 || count > Remaining)
            throw new VaultFormatException(VaultFormatError.Truncated);

        ReadOnlySpan<byte> bytes = data.Slice(position, count);
        position += count;
        return bytes;
    }

    public byte ReadByte()
    {
        return ReadBytes(1)[0];
    }

    public ushort ReadUInt16()
    {
        return BinaryPrimitives.ReadUInt16LittleEndian(ReadBytes(sizeof(ushort)));
    }

    public uint ReadUInt32()
    {
        return BinaryPrimitives.ReadUInt32LittleEndian(ReadBytes(sizeof(uint)));
    }

    public ulong ReadUInt64()
    {
        return BinaryPrimitives.ReadUInt64LittleEndian(ReadBytes(sizeof(ulong)));
    }

    public long ReadInt64()
    {
        return BinaryPrimitives.ReadInt64LittleEndian(ReadBytes(sizeof(long)));
    }

    /// <summary>
    /// A 32-bit length followed by that many bytes; a length over <paramref name="limit"/>
    /// is refused before anything is read.
    /// </summary>
    public ReadOnlySpan<byte> ReadBlock(int limit)
    {
        uint length = ReadUInt32();

        if (length > (uint)limit)
            throw new VaultFormatException(VaultFormatError.SettingsOutOfRange);

        return ReadBytes((int)length);
    }

    public readonly void ExpectEnd()
    {
        if (Remaining != 0)
            throw new VaultFormatException(VaultFormatError.Damaged);
    }
    #endregion
}
