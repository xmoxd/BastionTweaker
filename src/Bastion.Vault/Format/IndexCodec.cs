using System.Text.Json;
using Bastion.Vault.Enums;
using Bastion.Vault.Model;

namespace Bastion.Vault.Format;

/// <summary>
/// The index as JSON before encryption. It holds no secret, only what the list shows.
/// </summary>
public static class IndexCodec
{
    #region Static Methods
    public static byte[] Write(IReadOnlyList<VaultIndexEntry> entries)
    {
        return JsonSerializer.SerializeToUtf8Bytes([.. entries], VaultJsonContext.Default.ListVaultIndexEntry);
    }

    public static List<VaultIndexEntry> Read(ReadOnlySpan<byte> json)
    {
        try
        {
            List<VaultIndexEntry> entries = JsonSerializer.Deserialize(json, VaultJsonContext.Default.ListVaultIndexEntry) ?? throw new VaultFormatException(VaultFormatError.Damaged);

            if (entries.Count > VaultLimits.MaximumItemCount || entries.Select(entry => entry.Id).Distinct().Count() != entries.Count)
                throw new VaultFormatException(VaultFormatError.Damaged);

            return entries;
        }
        catch (JsonException exception)
        {
            throw new VaultFormatException(VaultFormatError.Damaged, exception);
        }
    }
    #endregion
}
