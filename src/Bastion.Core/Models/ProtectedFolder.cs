namespace Bastion.Core.Models;

/// <summary>
/// A folder Bastion must never clean, with the explanation of why.
/// </summary>
public sealed class ProtectedFolder
{
    #region Properties
    /// <summary>
    /// Full normalized path of the folder.
    /// </summary>
    public required string Path { get; init; }

    /// <summary>
    /// Key of the English explanation in the app resources.
    /// </summary>
    public required string ExplanationKey { get; init; }
    #endregion
}
