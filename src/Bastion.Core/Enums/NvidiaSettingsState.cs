namespace Bastion.Core.Enums;

/// <summary>
/// Whether the Nvidia driver's global settings could be read.
/// </summary>
public enum NvidiaSettingsState
{
    /// <summary>
    /// No Nvidia graphics card was found.
    /// </summary>
    NoCard,

    Read,

    /// <summary>
    /// The card is there, but the driver library was missing, not signed by Nvidia, or
    /// refused; the card is shown without its global settings.
    /// </summary>
    NotRead
}
