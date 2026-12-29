namespace Bastion.Core.Enums;

/// <summary>
/// Why checking for, downloading or starting an update did not work.
/// </summary>
public enum UpdateProblem
{
    /// <summary>
    /// GitHub could not be reached: no connection, a time-out or a refused connection.
    /// </summary>
    Offline,

    /// <summary>
    /// GitHub answered with an error, such as too many requests.
    /// </summary>
    Refused,

    /// <summary>
    /// The answer was not a release Bastion can use, or its download link is not on
    /// Bastion's own repository.
    /// </summary>
    BadRelease,

    /// <summary>
    /// GitHub published no SHA-256 fingerprint for the setup program, so it cannot be checked.
    /// </summary>
    NoFingerprint,

    /// <summary>
    /// The downloaded file did not match the fingerprint; it was deleted.
    /// </summary>
    Mismatch,

    /// <summary>
    /// The file could not be saved in Bastion's data folder.
    /// </summary>
    Disk,

    /// <summary>
    /// The setup program did not start.
    /// </summary>
    SetupNotStarted
}
