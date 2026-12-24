using Bastion.Vault.Enums;
using Bastion.Vault.Format;

namespace Bastion.Vault.Crypto;

/// <summary>
/// Argon2id's cost: memory in KiB and the number of passes, with one lane (the only
/// parallelism libsodium offers). Both are written in every header so they can be raised
/// later.
/// </summary>
public readonly record struct KdfParameters(uint MemoryKiB, uint Passes)
{
    #region Static Properties
    public static KdfParameters Minimum
    {
        get
        {
            return new KdfParameters(VaultLimits.MinimumMemoryKiB, VaultLimits.MinimumPasses);
        }
    }
    #endregion

    #region Public Methods
    /// <summary>
    /// Refuses settings below the floor or above the ceiling in <see cref="VaultLimits"/>,
    /// before any key derivation starts.
    /// </summary>
    public void Validate(uint parallelism)
    {
        if (MemoryKiB < VaultLimits.MinimumMemoryKiB || MemoryKiB > VaultLimits.MaximumMemoryKiB)
            throw new VaultFormatException(VaultFormatError.SettingsOutOfRange);

        if (Passes < VaultLimits.MinimumPasses || Passes > VaultLimits.MaximumPasses)
            throw new VaultFormatException(VaultFormatError.SettingsOutOfRange);

        if (parallelism != VaultLimits.Parallelism)
            throw new VaultFormatException(VaultFormatError.SettingsOutOfRange);
    }
    #endregion
}
