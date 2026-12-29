namespace Bastion.Vault.Enums;

public enum VaultLockReason
{
    /// <summary>
    /// The person chose "Lock now".
    /// </summary>
    LockNow,

    /// <summary>
    /// No input for the auto-lock time.
    /// </summary>
    Idle,

    WindowsLocked,

    Sleep,

    UserSwitched,

    /// <summary>
    /// Bastion is closing.
    /// </summary>
    Exit,

    /// <summary>
    /// The window closed to the notification area.
    /// </summary>
    Hidden,

    /// <summary>
    /// The vault was replaced, restored or its password changed.
    /// </summary>
    Changed
}
