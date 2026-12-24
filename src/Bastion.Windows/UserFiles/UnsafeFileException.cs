namespace Bastion.Windows.UserFiles;

/// <summary>
/// A file or folder Bastion refused to use: it is a link, or it resolves outside the
/// folder it was expected in. The file and whatever it points to are left untouched.
/// </summary>
public sealed class UnsafeFileException : IOException
{
    public UnsafeFileException()
    {
    }

    public UnsafeFileException(string message) : base(message)
    {
    }

    public UnsafeFileException(string message, Exception innerException) : base(message, innerException)
    {
    }
}
