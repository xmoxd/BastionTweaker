namespace Bastion.Core.Models;

/// <summary>
/// What one detector returns: its findings and, separately, anything it could not
/// check, such as a tool that needs administrator rights.
/// </summary>
public sealed class StorageDetectorResult
{
    #region Properties
    /// <summary>
    /// The findings, in no particular order.
    /// </summary>
    public IReadOnlyList<StorageFinding> Findings { get; init; } = [];

    /// <summary>
    /// English sentences describing what could not be checked.
    /// </summary>
    public IReadOnlyList<string> Issues { get; init; } = [];
    #endregion
}
