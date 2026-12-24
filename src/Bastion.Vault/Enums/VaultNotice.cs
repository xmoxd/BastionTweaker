namespace Bastion.Vault.Enums;

/// <summary>
/// Something unlocking noticed that the person should be told once.
/// </summary>
public enum VaultNotice
{
    None,
    StateMissing,
    OlderThanLastSeen
}
