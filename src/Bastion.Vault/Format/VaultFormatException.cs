using Bastion.Vault.Enums;

namespace Bastion.Vault.Format;

/// <summary>
/// A file that is not a vault Bastion can open, with the reason. The message never holds
/// any part of the file's contents.
/// </summary>
public sealed class VaultFormatException : Exception
{
    #region Properties
    public VaultFormatError Error { get; }
    #endregion

    public VaultFormatException(VaultFormatError error) : base(MessageFor(error))
    {
        Error = error;
    }

    public VaultFormatException(VaultFormatError error, Exception innerException) : base(MessageFor(error), innerException)
    {
        Error = error;
    }

    public VaultFormatException() : this(VaultFormatError.Damaged)
    {
    }

    public VaultFormatException(string message) : base(message)
    {
        Error = VaultFormatError.Damaged;
    }

    public VaultFormatException(string message, Exception innerException) : base(message, innerException)
    {
        Error = VaultFormatError.Damaged;
    }

    #region Static Methods
    private static string MessageFor(VaultFormatError error)
    {
        return error switch
        {
            VaultFormatError.NotAVault => "The file is not a Bastion vault.",
            VaultFormatError.UnknownVersion => "The vault was made by a newer or unknown version of Bastion.",
            VaultFormatError.SettingsOutOfRange => "The vault's settings are outside what Bastion accepts, so it was not opened.",
            VaultFormatError.Truncated => "The vault file is cut short.",
            VaultFormatError.WrongPassword => "The password or key is not right.",
            VaultFormatError.RolledBack => "The vault is older than the last one Bastion saw.",
            _ => "The vault file is damaged or was changed outside Bastion."
        };
    }
    #endregion
}
