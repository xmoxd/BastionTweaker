namespace Bastion.Windows.Security;

/// <summary>
/// Bastion's data folder, or the installed folder, could be changed by an account other
/// than administrators and SYSTEM, so Bastion refuses to use it.
/// </summary>
public sealed class TrustedStorageException : Exception
{
    #region Properties
    public string FolderPath { get; } = string.Empty;

    public string Reason { get; } = string.Empty;
    #endregion

    public TrustedStorageException()
    {
    }

    public TrustedStorageException(string message) : base(message)
    {
    }

    public TrustedStorageException(string message, Exception innerException) : base(message, innerException)
    {
    }

    public TrustedStorageException(string folderPath, string reason) : base($"Bastion will not use '{folderPath}': {reason}")
    {
        FolderPath = folderPath;
        Reason = reason;
    }
}
