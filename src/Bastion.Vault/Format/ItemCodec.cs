using System.Text;
using Bastion.Vault.Enums;
using Bastion.Vault.Model;
using Bastion.Vault.Services;

namespace Bastion.Vault.Format;

/// <summary>
/// An item's contents as bytes, before encryption: a fixed binary layout rather than JSON,
/// so secret values go from the decrypted buffer straight into zeroable
/// <see cref="SecretText"/> arrays without ever becoming .NET strings. Every count and
/// length is checked against <see cref="VaultLimits"/> while reading.
///
/// Version 2 adds the item's folder at the end. Version 1, which has none, is still read:
/// its items are in no folder. Version 3 adds, after the folder, when each backup code was
/// marked used. An item is written as version 2 while it has no backup codes, so earlier
/// versions of Bastion can still open it.
/// </summary>
public static class ItemCodec
{
    #region Constants
    private const byte FirstVersion = 1;
    private const byte FolderVersion = 2;
    private const byte Version = 3;
    private const int MaximumNameBytes = 4 * VaultLimits.MaximumTitleLength;
    private const int MaximumFolderBytes = 4 * VaultFolders.MaximumDepth * (VaultFolders.MaximumNameLength + 1);
    #endregion

    #region Static Methods
    /// <summary>
    /// Writes the item into <paramref name="writer"/>; the caller seals the bytes and then
    /// clears the writer.
    /// </summary>
    public static void Write(VaultItem item, ByteWriter writer)
    {
        bool hasCodes = item.Fields.Any(field => field.Kind == VaultFieldKind.BackupCode || field.UsedAt != null);
        writer.WriteByte(hasCodes ? Version : FolderVersion);
        writer.WriteByte((byte)item.Type);
        WriteText(writer, item.Title);
        writer.WriteUInt16((ushort)item.Tags.Count);

        foreach (string tag in item.Tags)
            WriteText(writer, tag);

        writer.WriteByte(item.Favourite ? (byte)1 : (byte)0);
        writer.WriteInt64(item.CreatedAt.ToUnixTimeMilliseconds());
        writer.WriteInt64(item.UpdatedAt.ToUnixTimeMilliseconds());
        writer.WriteByte(item.ExpiresAt.HasValue ? (byte)1 : (byte)0);
        writer.WriteInt64(item.ExpiresAt?.ToUnixTimeMilliseconds() ?? 0);
        writer.WriteUInt16((ushort)item.Fields.Count);

        foreach (VaultField field in item.Fields)
        {
            writer.WriteByte((byte)field.Kind);
            WriteText(writer, field.Name);
            writer.WriteBlock(field.Value.Bytes);
        }

        writer.WriteBlock(item.Notes.Bytes);
        writer.WriteUInt16((ushort)item.Attachments.Count);

        foreach (VaultAttachment attachment in item.Attachments)
        {
            writer.WriteBytes(attachment.Id.ToByteArray());
            WriteText(writer, attachment.FileName);
            writer.WriteInt64(attachment.Length);
        }

        writer.WriteUInt16((ushort)item.History.Count);

        foreach (VaultHistoryEntry entry in item.History)
        {
            writer.WriteInt64(entry.ChangedAt.ToUnixTimeMilliseconds());
            WriteText(writer, entry.FieldName);
            writer.WriteBlock(entry.Value.Bytes);
        }

        WriteText(writer, item.Folder);

        if (!hasCodes)
            return;

        List<int> used = [.. Enumerable.Range(0, item.Fields.Count).Where(index => item.Fields[index].UsedAt != null)];
        writer.WriteUInt16((ushort)used.Count);

        foreach (int index in used)
        {
            writer.WriteUInt16((ushort)index);
            writer.WriteInt64(item.Fields[index].UsedAt!.Value.ToUnixTimeMilliseconds());
        }
    }

    public static VaultItem Read(Guid id, ReadOnlySpan<byte> plaintext)
    {
        ByteReader reader = new ByteReader(plaintext);

        byte version = reader.ReadByte();

        if (version is not (FirstVersion or FolderVersion or Version))
            throw new VaultFormatException(VaultFormatError.UnknownVersion);

        VaultItem item = new VaultItem { Id = id };

        try
        {
            item.Type = ReadType(reader.ReadByte());
            item.Title = ReadText(ref reader);
            int tagCount = ReadCount(ref reader, VaultLimits.MaximumTagCount);

            for (int index = 0; index < tagCount; index++)
                item.Tags.Add(ReadText(ref reader));

            item.Favourite = reader.ReadByte() == 1;
            item.CreatedAt = DateTimeOffset.FromUnixTimeMilliseconds(reader.ReadInt64());
            item.UpdatedAt = DateTimeOffset.FromUnixTimeMilliseconds(reader.ReadInt64());
            bool hasExpiry = reader.ReadByte() == 1;
            long expires = reader.ReadInt64();
            item.ExpiresAt = hasExpiry ? DateTimeOffset.FromUnixTimeMilliseconds(expires) : null;
            int fieldCount = ReadCount(ref reader, VaultLimits.MaximumFieldCount);

            for (int index = 0; index < fieldCount; index++)
            {
                VaultFieldKind kind = ReadKind(reader.ReadByte());
                string name = ReadText(ref reader);
                item.Fields.Add(new VaultField(name, kind, new SecretText(reader.ReadBlock(VaultLimits.MaximumTextLength))));
            }

            item.Notes = new SecretText(reader.ReadBlock(VaultLimits.MaximumTextLength));
            int attachmentCount = ReadCount(ref reader, VaultLimits.MaximumAttachmentCount);

            for (int index = 0; index < attachmentCount; index++)
            {
                Guid attachmentId = new Guid(reader.ReadBytes(VaultLimits.IdLength));
                string fileName = ReadText(ref reader);
                long length = reader.ReadInt64();

                if (length < 0 || length > VaultLimits.MaximumAttachmentBytes)
                    throw new VaultFormatException(VaultFormatError.SettingsOutOfRange);

                item.Attachments.Add(new VaultAttachment(attachmentId, fileName, length));
            }

            int historyCount = ReadCount(ref reader, VaultLimits.MaximumHistoryCount);

            for (int index = 0; index < historyCount; index++)
            {
                DateTimeOffset changedAt = DateTimeOffset.FromUnixTimeMilliseconds(reader.ReadInt64());
                string fieldName = ReadText(ref reader);
                item.History.Add(new VaultHistoryEntry(changedAt, fieldName, new SecretText(reader.ReadBlock(VaultLimits.MaximumTextLength))));
            }

            if (version >= FolderVersion)
            {
                item.Folder = Encoding.UTF8.GetString(reader.ReadBlock(MaximumFolderBytes));

                if (!VaultFolders.IsValidPath(item.Folder))
                    throw new VaultFormatException(VaultFormatError.Damaged);
            }

            if (version == Version)
            {
                int usedCount = ReadCount(ref reader, item.Fields.Count);

                for (int index = 0; index < usedCount; index++)
                {
                    int fieldIndex = reader.ReadUInt16();

                    if (fieldIndex >= item.Fields.Count)
                        throw new VaultFormatException(VaultFormatError.Damaged);

                    item.Fields[fieldIndex].UsedAt = DateTimeOffset.FromUnixTimeMilliseconds(reader.ReadInt64());
                }
            }

            reader.ExpectEnd();
            return item;
        }
        catch (ArgumentException exception)
        {
            item.Dispose();
            throw new VaultFormatException(VaultFormatError.Damaged, exception);
        }
        catch (VaultFormatException)
        {
            item.Dispose();
            throw;
        }
    }

    private static void WriteText(ByteWriter writer, string text)
    {
        writer.WriteBlock(Encoding.UTF8.GetBytes(text));
    }

    private static string ReadText(ref ByteReader reader)
    {
        return Encoding.UTF8.GetString(reader.ReadBlock(MaximumNameBytes));
    }

    private static int ReadCount(ref ByteReader reader, int limit)
    {
        int count = reader.ReadUInt16();

        if (count > limit)
            throw new VaultFormatException(VaultFormatError.SettingsOutOfRange);

        return count;
    }

    private static VaultItemType ReadType(byte value)
    {
        if (!Enum.IsDefined((VaultItemType)value))
            throw new VaultFormatException(VaultFormatError.Damaged);

        return (VaultItemType)value;
    }

    private static VaultFieldKind ReadKind(byte value)
    {
        if (!Enum.IsDefined((VaultFieldKind)value))
            throw new VaultFormatException(VaultFormatError.Damaged);

        return (VaultFieldKind)value;
    }
    #endregion
}
