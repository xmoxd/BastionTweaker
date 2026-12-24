using Bastion.Core.Enums;

namespace Bastion.Core.Models;

/// <summary>
/// One piece of hardware Windows knows about: a disk's model, the board's maker or a
/// device's name or maker.
/// </summary>
public sealed record HardwareDevice(HardwareKind Kind, string Name);
