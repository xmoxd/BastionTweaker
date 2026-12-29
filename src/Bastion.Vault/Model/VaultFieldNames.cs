namespace Bastion.Vault.Model;

/// <summary>
/// The standard fields' names as stored. The app shows each with its own label.
/// </summary>
public static class VaultFieldNames
{
    #region Constants
    public const string Username = "username";
    public const string Password = "password";
    public const string Website = "website";
    public const string Service = "service";
    public const string Token = "token";
    public const string Scopes = "scopes";
    public const string Created = "created";
    public const string Expires = "expires";
    public const string Subject = "subject";
    public const string Issuer = "issuer";
    public const string Thumbprint = "thumbprint";
    public const string ValidFrom = "validFrom";
    public const string Passphrase = "passphrase";
    public const string Note = "note";

    /// <summary>
    /// Backup codes are fields of their own kind named backupCode1, backupCode2 and so on.
    /// </summary>
    public const string BackupCodePrefix = "backupCode";

    /// <summary>
    /// The name a replaced set of backup codes is kept under in the item's history.
    /// </summary>
    public const string BackupCodes = "backupCodes";
    #endregion
}
