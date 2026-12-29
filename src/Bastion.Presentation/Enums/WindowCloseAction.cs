namespace Bastion.Presentation.Enums;

/// <summary>
/// What closing the main window does.
/// </summary>
public enum WindowCloseAction
{
    /// <summary>
    /// Bastion quits.
    /// </summary>
    Quit,

    /// <summary>
    /// The window hides and Bastion keeps running in the notification area.
    /// </summary>
    Hide
}
