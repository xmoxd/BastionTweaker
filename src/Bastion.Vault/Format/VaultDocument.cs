using Bastion.Vault.Crypto;
using Bastion.Vault.Enums;

namespace Bastion.Vault.Format;

/// <summary>
/// A vault file as it sits on disk, still encrypted. Reading it checks the layout and the
/// header limits only; nothing is decrypted.
///
/// Layout: header (<see cref="VaultHeader"/>), generation u64, saved-at i64 (Unix ms),
/// the vault key wrapped by the password key (72 bytes), the vault key wrapped by the
/// recovery key (72 bytes), the sealed index as a length-prefixed block, then the item
/// count u32 and for each item its id (16 bytes), revision u32 and sealed contents as a
/// length-prefixed block.
/// </summary>
public sealed class VaultDocument
{
    #region Properties
    public VaultHeader Header { get; set; }

    public ulong Generation { get; set; }

    public DateTimeOffset SavedAt { get; set; }

    public byte[] PasswordWrap { get; set; }

    public byte[] RecoveryWrap { get; set; }

    public byte[] SealedIndex { get; set; } = [];

    public Dictionary<Guid, SealedItem> Items { get; } = [];
    #endregion

    public VaultDocument(VaultHeader header, byte[] passwordWrap, byte[] recoveryWrap)
    {
        Header = header;
        PasswordWrap = passwordWrap;
        RecoveryWrap = recoveryWrap;
    }

    #region Public Methods
    /// <summary>
    /// Everything before the index: the bytes the index is bound to.
    /// </summary>
    public byte[] PrefixBytes()
    {
        ByteWriter writer = new ByteWriter(VaultHeader.Size + 16 + 2 * VaultCrypto.WrappedKeySize);
        WritePrefix(writer);
        return writer.ToArray();
    }

    public byte[] ToBytes()
    {
        ByteWriter writer = new ByteWriter(VaultHeader.Size + 256 + SealedIndex.Length + Items.Values.Sum(item => item.Sealed.Length + 32));
        WritePrefix(writer);
        writer.WriteBlock(SealedIndex);
        writer.WriteUInt32((uint)Items.Count);

        foreach ((Guid id, SealedItem item) in Items.OrderBy(pair => pair.Key))
        {
            writer.WriteBytes(id.ToByteArray());
            writer.WriteUInt32(item.Revision);
            writer.WriteBlock(item.Sealed);
        }

        return writer.ToArray();
    }
    #endregion

    #region Private Methods
    private void WritePrefix(ByteWriter writer)
    {
        Header.Write(writer);
        writer.WriteUInt64(Generation);
        writer.WriteInt64(SavedAt.ToUnixTimeMilliseconds());
        writer.WriteBytes(PasswordWrap);
        writer.WriteBytes(RecoveryWrap);
    }
    #endregion

    #region Static Methods
    public static VaultDocument Read(ReadOnlySpan<byte> bytes)
    {
        ByteReader reader = new ByteReader(bytes);
        VaultHeader header = VaultHeader.Read(ref reader);
        ulong generation = reader.ReadUInt64();
        DateTimeOffset savedAt = DateTimeOffset.FromUnixTimeMilliseconds(Math.Clamp(reader.ReadInt64(), 0, DateTimeOffset.MaxValue.ToUnixTimeMilliseconds()));
        byte[] passwordWrap = reader.ReadBytes(VaultCrypto.WrappedKeySize).ToArray();
        byte[] recoveryWrap = reader.ReadBytes(VaultCrypto.WrappedKeySize).ToArray();
        VaultDocument document = new VaultDocument(header, passwordWrap, recoveryWrap) { Generation = generation, SavedAt = savedAt };
        document.SealedIndex = reader.ReadBlock(VaultLimits.MaximumIndexBytes).ToArray();
        uint count = reader.ReadUInt32();

        if (count > VaultLimits.MaximumItemCount)
            throw new VaultFormatException(VaultFormatError.SettingsOutOfRange);

        for (uint index = 0; index < count; index++)
        {
            Guid id = new Guid(reader.ReadBytes(VaultLimits.IdLength));
            uint revision = reader.ReadUInt32();
            byte[] sealedItem = reader.ReadBlock(VaultLimits.MaximumItemBytes).ToArray();

            if (!document.Items.TryAdd(id, new SealedItem(revision, sealedItem)))
                throw new VaultFormatException(VaultFormatError.Damaged);
        }

        reader.ExpectEnd();
        return document;
    }
    #endregion
}

/// <summary>
/// One item's encrypted contents and the revision they were sealed with.
/// </summary>
public sealed record SealedItem(uint Revision, byte[] Sealed);
