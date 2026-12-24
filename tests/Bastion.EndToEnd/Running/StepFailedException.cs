namespace Bastion.EndToEnd.Running;

/// <summary>
/// A check in a step did not hold. The message says what was expected and what the
/// machine or the window showed instead.
/// </summary>
public sealed class StepFailedException : Exception
{
    public StepFailedException()
    {
    }

    public StepFailedException(string message) : base(message)
    {
    }

    public StepFailedException(string message, Exception innerException) : base(message, innerException)
    {
    }
}
