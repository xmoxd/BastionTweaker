namespace Bastion.Presentation.Constants;

/// <summary>
/// Values passed to pages when navigating, telling them to start something at once or
/// which of their views to show.
/// </summary>
public static class NavigationParameters
{
    #region Constants
    /// <summary>
    /// Sent to the Clean page by "Scan now" on Home: start a scan on arrival.
    /// </summary>
    public const string StartScan = "StartScan";

    /// <summary>
    /// Sent to the Clean page by its Clean up tab: show the categories to clean.
    /// </summary>
    public const string CleanUp = "CleanUp";

    /// <summary>
    /// Sent to the Clean page by its Large files tab: show the largest files.
    /// </summary>
    public const string LargeFiles = "LargeFiles";

    /// <summary>
    /// Sent to the Subscriptions page by Home's "Add subscription" shortcut: open the editor
    /// for a new subscription.
    /// </summary>
    public const string AddSubscription = "AddSubscription";

    /// <summary>
    /// Sent to the Health page when it is shown inside Home, below the PC health cards.
    /// </summary>
    public const string Embedded = "Embedded";
    #endregion
}
