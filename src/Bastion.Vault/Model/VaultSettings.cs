namespace Bastion.Vault.Model;

/// <summary>
/// The vault's settings, kept beside the vault and protected for the Windows user. They
/// hold no secret: lock and clipboard times, whether Windows Hello is on, the exposed
/// secrets findings the person chose to ignore (paths only) and the expiry dates of
/// items (dates only, no titles), so Home can say something expires soon while the
/// vault is locked.
/// </summary>
public sealed record VaultSettings
{
    #region Constants
    public const int DefaultAutoLockMinutes = 5;
    public const int DefaultClipboardSeconds = 30;
    #endregion

    #region Static Fields
    public static readonly IReadOnlyList<int> AutoLockChoices = [1, 2, 5, 10, 15, 30, 60];
    public static readonly IReadOnlyList<int> ClipboardChoices = [10, 20, 30, 60, 90];
    #endregion

    #region Properties
    public int AutoLockMinutes { get; init; } = DefaultAutoLockMinutes;

    public bool LockWithWindows { get; init; } = true;

    public bool HelloEnabled { get; init; }

    public int ClipboardSeconds { get; init; } = DefaultClipboardSeconds;

    public IReadOnlyList<string> IgnoredFindings { get; init; } = [];

    public IReadOnlyList<DateTimeOffset> ExpiryDates { get; init; } = [];
    #endregion
}
