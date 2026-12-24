namespace Bastion.Vault.Enums;

/// <summary>
/// Why a vault, backup or export file was refused before or while it was opened.
/// </summary>
public enum VaultFormatError
{
    NotAVault,
    UnknownVersion,
    SettingsOutOfRange,
    Truncated,
    Damaged,
    WrongPassword,
    RolledBack
}
