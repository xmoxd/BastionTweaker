namespace Bastion.Core.Models;

/// <summary>
/// Size and free space of one fixed drive.
/// </summary>
public sealed class DriveSummary
{
    #region Properties
    /// <summary>
    /// The drive's root, such as "C:\".
    /// </summary>
    public required string RootPath { get; init; }

    /// <summary>
    /// The volume label, or an empty string when the drive has none.
    /// </summary>
    public string Label { get; init; } = string.Empty;

    public long TotalSize { get; init; }

    /// <summary>
    /// Free space on the drive, in bytes, whether or not quotas allow the user to use it.
    /// </summary>
    public long FreeSpace { get; init; }
    #endregion
}
