namespace Bastion.Presentation.Constants;

/// <summary>
/// Values passed to pages when navigating, telling them to start something at once.
/// </summary>
public static class NavigationParameters
{
    #region Constants
    /// <summary>
    /// Sent to the Clean page by "Scan now" on Home: start a scan on arrival.
    /// </summary>
    public const string StartScan = "StartScan";
    #endregion
}
