namespace Bastion.Core.Models;

/// <summary>
/// A file or folder to move into a folder on another drive, keeping its name.
/// </summary>
public sealed class MoveRequest
{
    #region Properties
    public required string SourcePath { get; init; }

    public required string DestinationFolder { get; init; }

    /// <summary>
    /// When true, the destination folder and any missing folder above it are created, as new
    /// only and never through a link, and removed again when the move does not finish.
    /// </summary>
    public bool CreateDestinationFolder { get; init; }
    #endregion
}
