using Bastion.Core.Enums;

namespace Bastion.Core.Exceptions;

/// <summary>
/// The downloaded setup program's SHA-256 fingerprint is not the one GitHub published. The
/// file is already deleted when this is thrown.
/// </summary>
public sealed class UpdateMismatchException : UpdateException
{
    #region Properties
    public string Expected { get; } = string.Empty;

    public string Actual { get; } = string.Empty;
    #endregion

    public UpdateMismatchException() : base(UpdateProblem.Mismatch, string.Empty)
    {
    }

    public UpdateMismatchException(string message) : base(UpdateProblem.Mismatch, message)
    {
    }

    public UpdateMismatchException(string message, Exception innerException) : base(UpdateProblem.Mismatch, message, innerException)
    {
    }

    public UpdateMismatchException(string expected, string actual, string message) : base(UpdateProblem.Mismatch, message)
    {
        Expected = expected;
        Actual = actual;
    }
}
