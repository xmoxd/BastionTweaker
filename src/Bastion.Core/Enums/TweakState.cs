namespace Bastion.Core.Enums;

/// <summary>
/// How a tweak stands on this PC right now.
/// </summary>
public enum TweakState
{
    /// <summary>
    /// Every change the tweak makes is in place.
    /// </summary>
    On,

    /// <summary>
    /// The tweak is not in place, or only part of it is.
    /// </summary>
    Off,

    /// <summary>
    /// The tweak does not apply here, for example hibernation is turned off, so it is hidden.
    /// </summary>
    NotApplicable
}
