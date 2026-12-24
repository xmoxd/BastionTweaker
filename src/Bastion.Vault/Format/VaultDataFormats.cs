using Bastion.Core.Enums;
using Bastion.Core.Persistence;
using Bastion.Vault.Model;

namespace Bastion.Vault.Format;

/// <summary>
/// The formats of the vault's two small files beside it. The vault file itself carries its
/// own format version in its header. A state or settings file that cannot be read is never
/// set aside or written over: Bastion uses safe values in memory and says so.
/// </summary>
public static class VaultDataFormats
{
    #region Constants
    public const int CurrentVersion = 1;
    #endregion

    #region Static Fields
    public static readonly DataFormat<VaultState> State = new DataFormat<VaultState>(DataKind.VaultState, CurrentVersion, VaultJsonContext.Default.VaultState, []);

    public static readonly DataFormat<VaultSettings> Settings = new DataFormat<VaultSettings>(DataKind.VaultSettings, CurrentVersion, VaultJsonContext.Default.VaultSettings, []);
    #endregion
}
