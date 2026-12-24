namespace Bastion.Windows.Processes;

/// <summary>
/// Bastion runs elevated and could not start a program with the signed-in user's own,
/// non-elevated rights. Callers treat it like any other failure to run the program.
/// </summary>
public sealed class UserRightsUnavailableException : InvalidOperationException
{
    public UserRightsUnavailableException()
    {
    }

    public UserRightsUnavailableException(string message) : base(message)
    {
    }

    public UserRightsUnavailableException(string message, Exception innerException) : base(message, innerException)
    {
    }
}
