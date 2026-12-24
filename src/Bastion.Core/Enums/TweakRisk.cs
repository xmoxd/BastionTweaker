namespace Bastion.Core.Enums;

/// <summary>
/// The label a tweak carries on the Tweaks page.
/// </summary>
public enum TweakRisk
{
    /// <summary>
    /// Well understood and fully reversible; "Recommended for this PC" applies these.
    /// </summary>
    Safe,

    /// <summary>
    /// Fine for some PCs and not for others, so it is only ever applied by hand.
    /// </summary>
    YourChoice
}
