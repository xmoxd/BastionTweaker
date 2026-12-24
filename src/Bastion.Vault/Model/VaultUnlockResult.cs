using Bastion.Vault.Enums;

namespace Bastion.Vault.Model;

/// <summary>
/// How an unlock went. <see cref="Wait"/> is how long before the next try is accepted;
/// <see cref="Error"/> says why a file was refused.
/// </summary>
public sealed record VaultUnlockResult(VaultUnlockOutcome Outcome, VaultNotice Notice, TimeSpan Wait, VaultFormatError? Error)
{
    #region Static Methods
    public static VaultUnlockResult Of(VaultUnlockOutcome outcome)
    {
        return new VaultUnlockResult(outcome, VaultNotice.None, TimeSpan.Zero, null);
    }
    #endregion
}
