namespace Bastion.Core.Enums;

/// <summary>
/// Why a move to another drive was refused before anything was copied.
/// </summary>
public enum MoveRefusal
{
    None,

    /// <summary>
    /// The source is gone or could not be opened.
    /// </summary>
    SourceMissing,

    /// <summary>
    /// The source itself is a link or junction; Bastion never follows links.
    /// </summary>
    SourceIsLink,

    /// <summary>
    /// The folder holds a link or junction, which a copy could not keep as it is.
    /// </summary>
    HoldsLink,

    /// <summary>
    /// A file is only in the cloud and would have to be downloaded first.
    /// </summary>
    CloudOnly,

    /// <summary>
    /// A file is encrypted for the user by Windows, and a copy could lose that.
    /// </summary>
    Encrypted,

    /// <summary>
    /// A file has more than one hard link, so removing one name would not free its space and
    /// the copy would split it in two.
    /// </summary>
    HardLinks,

    /// <summary>
    /// Another program has a file open for writing or deleting.
    /// </summary>
    InUse,

    /// <summary>
    /// The destination folder is the source or lies inside it.
    /// </summary>
    DestinationInsideSource,

    /// <summary>
    /// Something with the same name already exists in the destination folder.
    /// </summary>
    DestinationExists,

    /// <summary>
    /// The destination folder is gone, is a link, or could not be opened.
    /// </summary>
    DestinationUnavailable,

    /// <summary>
    /// The destination is on the same drive as the source.
    /// </summary>
    SameDrive,

    /// <summary>
    /// The destination drive has too little free space for the copy and a margin.
    /// </summary>
    NotEnoughSpace,

    /// <summary>
    /// The source is a game's folder, or holds or lies inside one; its launcher moves it.
    /// </summary>
    GameFolder,

    /// <summary>
    /// The source is, holds or lies inside a system, protected or installed program's folder.
    /// </summary>
    NotAllowed,

    /// <summary>
    /// Your own rights do not allow reading, writing or deleting something involved.
    /// </summary>
    AccessDenied,

    /// <summary>
    /// The folder holds more files than one move handles safely.
    /// </summary>
    TooManyFiles
}
