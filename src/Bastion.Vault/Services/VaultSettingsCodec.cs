using Bastion.Core.Persistence;
using Bastion.Vault.Format;
using Bastion.Vault.Model;

namespace Bastion.Vault.Services;

/// <summary>
/// Reads and writes <see cref="VaultSettings"/>. What is read back is untrusted input: a
/// file that is too large or does not parse gives the defaults, times outside the offered
/// choices fall back to their defaults, and the lists are cut to fixed limits.
/// </summary>
public static class VaultSettingsCodec
{
    #region Constants
    public const int MaximumBytes = 4 * 1024 * 1024;
    public const int MaximumIgnored = 5_000;
    public const int MaximumPathLength = 1_024;
    public const int MaximumExpiryDates = VaultLimits.MaximumItemCount;
    #endregion

    #region Static Methods
    public static byte[] Serialize(VaultSettings settings)
    {
        return DataFileReader.Write(VaultDataFormats.Settings, Clean(settings));
    }

    public static VaultSettings Parse(ReadOnlySpan<byte> json)
    {
        return TryParse(json) ?? new VaultSettings();
    }

    /// <summary>
    /// Null when the file cannot be read; the vault then uses the defaults without writing
    /// over the file until the person changes a vault setting.
    /// </summary>
    public static VaultSettings? TryParse(ReadOnlySpan<byte> json)
    {
        if (json.IsEmpty || json.Length > MaximumBytes)
            return null;

        VaultSettings? settings = DataFileReader.Read(VaultDataFormats.Settings, json).Value;
        return settings == null ? null : Clean(settings);
    }

    private static VaultSettings Clean(VaultSettings settings)
    {
        return settings with
        {
            AutoLockMinutes = VaultSettings.AutoLockChoices.Contains(settings.AutoLockMinutes) ? settings.AutoLockMinutes : VaultSettings.DefaultAutoLockMinutes,
            ClipboardSeconds = VaultSettings.ClipboardChoices.Contains(settings.ClipboardSeconds) ? settings.ClipboardSeconds : VaultSettings.DefaultClipboardSeconds,
            IgnoredFindings = [.. (settings.IgnoredFindings ?? []).Where(path => !string.IsNullOrEmpty(path) && path.Length <= MaximumPathLength && !path.Any(char.IsControl)).Distinct(StringComparer.OrdinalIgnoreCase).Take(MaximumIgnored)],
            ExpiryDates = [.. (settings.ExpiryDates ?? []).Take(MaximumExpiryDates)]
        };
    }
    #endregion
}
