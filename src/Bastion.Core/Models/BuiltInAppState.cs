using Bastion.Core.Enums;

namespace Bastion.Core.Models;

/// <summary>
/// One app of the built-in list on this PC: present, removed by Bastion, or back again.
/// </summary>
public sealed record BuiltInAppState
{
    #region Properties
    public required BuiltInAppDefinition Definition { get; init; }

    public BuiltInAppStatus Status { get; init; }

    /// <summary>
    /// The package as Windows has it now; null once it is removed.
    /// </summary>
    public BuiltInPackage? Package { get; init; }

    /// <summary>
    /// Bastion's latest removal of it, when there is one and it was not restored since.
    /// </summary>
    public AppChange? Removal { get; init; }
    #endregion
}
