namespace Bastion.Core.Enums;

/// <summary>
/// Why cards should wait, as Windows tells it.
/// </summary>
public enum NotificationQuiet
{
    /// <summary>
    /// Nothing in the way.
    /// </summary>
    None,

    /// <summary>
    /// A game, a full-screen app or a presentation is in front.
    /// </summary>
    FullScreen,

    /// <summary>
    /// Do not disturb or quiet hours are on.
    /// </summary>
    DoNotDisturb
}
