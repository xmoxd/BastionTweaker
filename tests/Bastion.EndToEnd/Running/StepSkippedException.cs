namespace Bastion.EndToEnd.Running;

/// <summary>
/// The step cannot be checked on this machine, for example because a tool it needs is not
/// installed. The step is reported as skipped, with the reason.
/// </summary>
public sealed class StepSkippedException : Exception
{
    public StepSkippedException()
    {
    }

    public StepSkippedException(string message) : base(message)
    {
    }

    public StepSkippedException(string message, Exception innerException) : base(message, innerException)
    {
    }
}
