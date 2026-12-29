using System.Text.Json;
using Bastion.Vault.Enums;
using Bastion.Vault.Model;
using Bastion.Vault.Services;

namespace Bastion.Vault.Format;

/// <summary>
/// The index as JSON before encryption. It holds no secret, only what the list shows: the
/// items' entries and the vault's folders, empty ones included.
///
/// Version 2 is an object with "entries" and "folders". Version 1, written before folders
/// existed, is a bare array of entries and is still read, with no folders.
/// </summary>
public static class IndexCodec
{
    #region Constants
    public const int Version = 2;
    private const byte ArrayStart = (byte)'[';
    #endregion

    #region Static Methods
    public static byte[] Write(IReadOnlyList<VaultIndexEntry> entries, IReadOnlyList<string> folders)
    {
        VaultIndexFile file = new VaultIndexFile { Version = Version, Entries = [.. entries], Folders = [.. folders] };
        return JsonSerializer.SerializeToUtf8Bytes(file, VaultJsonContext.Default.VaultIndexFile);
    }

    public static VaultIndexContents Read(ReadOnlySpan<byte> json)
    {
        try
        {
            List<VaultIndexEntry> entries;
            List<string> folders;

            if (FirstByte(json) == ArrayStart)
            {
                entries = JsonSerializer.Deserialize(json, VaultJsonContext.Default.ListVaultIndexEntry) ?? throw new VaultFormatException(VaultFormatError.Damaged);
                folders = [];
            }
            else
            {
                VaultIndexFile file = JsonSerializer.Deserialize(json, VaultJsonContext.Default.VaultIndexFile) ?? throw new VaultFormatException(VaultFormatError.Damaged);

                if (file.Version != Version || file.Entries == null || file.Folders == null)
                    throw new VaultFormatException(VaultFormatError.Damaged);

                entries = file.Entries;
                folders = file.Folders;
            }

            // An entry written before folders existed has no folder; the generated reader
            // sets a missing property to null rather than to its default.
            entries = [.. entries.Select(entry => entry.Folder == null ? entry with { Folder = string.Empty } : entry)];

            if (entries.Count > VaultLimits.MaximumItemCount || entries.Select(entry => entry.Id).Distinct().Count() != entries.Count)
                throw new VaultFormatException(VaultFormatError.Damaged);

            if (folders.Count > VaultFolders.MaximumFolderCount || !folders.All(VaultFolders.IsValidPath) || entries.Any(entry => !VaultFolders.IsValidPath(entry.Folder)))
                throw new VaultFormatException(VaultFormatError.Damaged);

            return new VaultIndexContents(entries, VaultFolders.Complete(folders.Concat(entries.Select(entry => entry.Folder))));
        }
        catch (JsonException exception)
        {
            throw new VaultFormatException(VaultFormatError.Damaged, exception);
        }
    }

    private static byte FirstByte(ReadOnlySpan<byte> json)
    {
        foreach (byte value in json)
        {
            if (value is not ((byte)' ' or (byte)'\t' or (byte)'\r' or (byte)'\n'))
                return value;
        }

        return 0;
    }
    #endregion
}

/// <summary>
/// The decrypted index: the items' entries and every folder, each folder that holds one
/// of them included.
/// </summary>
public sealed record VaultIndexContents(List<VaultIndexEntry> Entries, List<string> Folders);

/// <summary>
/// The index as it is written, version 2.
/// </summary>
public sealed record VaultIndexFile
{
    public int Version { get; init; }

    public List<VaultIndexEntry>? Entries { get; init; }

    public List<string>? Folders { get; init; }
}
