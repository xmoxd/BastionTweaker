namespace Bastion.Core.Enums;

/// <summary>
/// Why Bastion will not unlock a path or act on a holder.
/// </summary>
public enum UnlockRefusalReason
{
    NotFound,

    WindowsFolder,

    ProgramFiles,

    ProtectedFolder,

    DriveRoot,

    BastionFiles,

    CriticalProcess,

    Antivirus,

    Bastion,

    WindowsService,

    /// <summary>
    /// The process is no longer the one that was listed: it exited, or its image or start
    /// time changed.
    /// </summary>
    ProcessChanged,

    /// <summary>
    /// Bastion could not open the process to act on it.
    /// </summary>
    NoAccess
}
