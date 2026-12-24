using Bastion.Vault.Crypto;
using Bastion.Vault.Enums;

namespace Bastion.Vault.Format;

/// <summary>
/// The part of a vault that stays the same between saves: the format version, the
/// Argon2id settings and salt, and the vault's id. It is stored as plain bytes and
/// authenticated, as associated data, by the password's copy of the vault key and by
/// the index, so changing any of it makes the vault refuse to open.
///
/// Layout (little-endian): magic "BSTV", version u16, parallelism u32, memory KiB u32,
/// passes u32, salt 16 bytes, vault id 16 bytes.
/// </summary>
public sealed record VaultHeader(ushort Version, KdfParameters Kdf, byte[] Salt, Guid VaultId)
{
    #region Constants
    public const int Size = 4 + 2 + 4 + 4 + 4 + VaultLimits.SaltLength + VaultLimits.IdLength;
    #endregion

    #region Static Fields
    private static readonly byte[] magic = "BSTV"u8.ToArray();
    #endregion

    #region Public Methods
    public void Write(ByteWriter writer)
    {
        Write(writer, magic);
    }

    public void Write(ByteWriter writer, ReadOnlySpan<byte> fileMagic)
    {
        writer.WriteBytes(fileMagic);
        writer.WriteUInt16(Version);
        writer.WriteUInt32(VaultLimits.Parallelism);
        writer.WriteUInt32(Kdf.MemoryKiB);
        writer.WriteUInt32(Kdf.Passes);
        writer.WriteBytes(Salt);
        writer.WriteBytes(VaultId.ToByteArray());
    }

    public byte[] ToBytes()
    {
        ByteWriter writer = new ByteWriter(Size);
        Write(writer);
        return writer.ToArray();
    }
    #endregion

    #region Static Methods
    public static VaultHeader CreateNew(KdfParameters kdf)
    {
        return new VaultHeader(VaultLimits.FormatVersion, kdf, VaultCrypto.RandomBytes(VaultLimits.SaltLength), Guid.NewGuid());
    }

    /// <summary>
    /// Reads and checks the header against the fixed limits. A file that fails here is
    /// refused before any key derivation is attempted.
    /// </summary>
    public static VaultHeader Read(ref ByteReader reader, ReadOnlySpan<byte> expectedMagic)
    {
        if (reader.Remaining < Size)
            throw new VaultFormatException(reader.Remaining < 4 ? VaultFormatError.NotAVault : VaultFormatError.Truncated);

        if (!reader.ReadBytes(4).SequenceEqual(expectedMagic))
            throw new VaultFormatException(VaultFormatError.NotAVault);

        ushort version = reader.ReadUInt16();

        if (version != VaultLimits.FormatVersion)
            throw new VaultFormatException(VaultFormatError.UnknownVersion);

        uint parallelism = reader.ReadUInt32();
        KdfParameters kdf = new KdfParameters(reader.ReadUInt32(), reader.ReadUInt32());
        kdf.Validate(parallelism);
        byte[] salt = reader.ReadBytes(VaultLimits.SaltLength).ToArray();
        Guid vaultId = new Guid(reader.ReadBytes(VaultLimits.IdLength));
        return new VaultHeader(version, kdf, salt, vaultId);
    }

    public static VaultHeader Read(ref ByteReader reader)
    {
        return Read(ref reader, magic);
    }
    #endregion
}
