namespace Bastion.Core.Enums;

/// <summary>
/// What a notification's button does. Kept as one of these with a page name at most, so a
/// saved notification can never run anything else.
/// </summary>
public enum NotificationCommand
{
    /// <summary>
    /// Closes the card and does nothing else, as Later does.
    /// </summary>
    Dismiss,

    /// <summary>
    /// Opens the page the argument names, a bastion-tweaker: link word such as "clean".
    /// </summary>
    OpenPage,

    InstallUpdate,

    CheckForUpdates,

    OpenReleasePage
}
