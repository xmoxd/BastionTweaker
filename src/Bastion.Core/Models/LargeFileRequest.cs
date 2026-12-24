namespace Bastion.Core.Models;

/// <summary>
/// Which drives Large files searches and the smallest size it lists.
/// </summary>
public sealed class LargeFileRequest
{
    #region Properties
    /// <summary>
    /// The root of each drive to search, such as C:\.
    /// </summary>
    public required IReadOnlyList<string> DriveRoots { get; init; }

    public required long MinimumSize { get; init; }
    #endregion
}
