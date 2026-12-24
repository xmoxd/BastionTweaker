namespace Bastion.Core.Models;

/// <summary>
/// A folder the disk map could not read, with the reason Windows gave.
/// </summary>
public sealed class UnreadableFolder
{
    #region Properties
    /// <summary>
    /// Full path of the folder.
    /// </summary>
    public required string Path { get; init; }

    /// <summary>
    /// The Win32 error code, such as 5 for access denied.
    /// </summary>
    public int ErrorCode { get; init; }

    /// <summary>
    /// The system message for the error code.
    /// </summary>
    public required string Reason { get; init; }
    #endregion
}
