namespace Bastion.Core.Enums;

/// <summary>
/// How much a clean takes from a scan.
/// </summary>
public enum CleanSelectionMode
{
    /// <summary>
    /// The safe items only.
    /// </summary>
    Quick,

    /// <summary>
    /// The safe items and the review items Bastion suggests: NuGet package versions no
    /// project uses whose files are older than 90 days.
    /// </summary>
    Full,

    /// <summary>
    /// Exactly the items the person ticked. Protected items can never be ticked.
    /// </summary>
    Custom
}
