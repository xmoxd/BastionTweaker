using Bastion.Core.Enums;

namespace Bastion.Core.Models;

/// <summary>
/// The hardware a service or an app is made for. It is present when any device of the
/// kind has a name that contains one of the names.
/// </summary>
public sealed class HardwareRequirement
{
    #region Properties
    public HardwareKind Kind { get; init; }

    public IReadOnlyList<string> Names { get; init; } = [];

    /// <summary>
    /// How the hardware is called in "No {0} in this PC.", such as "Samsung drive".
    /// </summary>
    public required string Description { get; init; }
    #endregion
}
