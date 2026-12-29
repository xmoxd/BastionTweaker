using Bastion.Core.Enums;

namespace Bastion.Core.Exceptions;

/// <summary>
/// Checking for, downloading or starting an update did not work. The message is the
/// technical reason, for the details; <see cref="Problem"/> says which text to show.
/// </summary>
public class UpdateException : Exception
{
    #region Properties
    public UpdateProblem Problem { get; }
    #endregion

    public UpdateException() : this(UpdateProblem.BadRelease, string.Empty)
    {
    }

    public UpdateException(string message) : this(UpdateProblem.BadRelease, message)
    {
    }

    public UpdateException(string message, Exception innerException) : base(message, innerException)
    {
        Problem = UpdateProblem.BadRelease;
    }

    public UpdateException(UpdateProblem problem, string message) : base(message)
    {
        Problem = problem;
    }

    public UpdateException(UpdateProblem problem, string message, Exception innerException) : base(message, innerException)
    {
        Problem = problem;
    }
}
