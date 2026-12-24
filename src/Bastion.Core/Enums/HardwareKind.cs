namespace Bastion.Core.Enums;

/// <summary>
/// Where a piece of hardware shows up in Windows' inventory.
/// </summary>
public enum HardwareKind
{
    /// <summary>
    /// A disk drive, by its model name.
    /// </summary>
    Disk,

    /// <summary>
    /// The motherboard or the PC itself, by its maker.
    /// </summary>
    Board,

    /// <summary>
    /// Any other device, by its name or maker.
    /// </summary>
    Device
}
