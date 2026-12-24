namespace Bastion.Presentation.Enums;

/// <summary>
/// The steps of the Clean page, one Figma screen each.
/// </summary>
public enum CleanPageState
{
    /// <summary>
    /// Before a scan.
    /// </summary>
    Ready,

    Scanning,

    /// <summary>
    /// What is safe to clean and what needs review.
    /// </summary>
    Results,

    Cleaning,

    /// <summary>
    /// After cleaning: freed space and skipped items.
    /// </summary>
    Finished
}
