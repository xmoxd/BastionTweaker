namespace Bastion.Core.Enums;

/// <summary>
/// How a clean run ended.
/// </summary>
public enum CleanOutcome
{
    /// <summary>
    /// A plan was made; nothing was deleted.
    /// </summary>
    Planned,

    /// <summary>
    /// The plan was applied. Items may still have been skipped; each skip is recorded.
    /// </summary>
    Completed,

    /// <summary>
    /// The plan was missing or too old, so nothing was deleted.
    /// </summary>
    Refused
}
