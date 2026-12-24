namespace Bastion.EndToEnd.Running;

/// <summary>
/// Windows behaved differently from what the step expects, without the app being at
/// fault, for example a setting that a newer build no longer honours. The step is reported
/// as a finding instead of passing or failing.
/// </summary>
public sealed class FindingException : Exception
{
    public FindingException()
    {
    }

    public FindingException(string message) : base(message)
    {
    }

    public FindingException(string message, Exception innerException) : base(message, innerException)
    {
    }
}
