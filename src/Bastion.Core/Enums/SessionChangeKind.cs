namespace Bastion.Core.Enums;

/// <summary>
/// One kind of change a game session makes, each written down before it is made.
/// </summary>
public enum SessionChangeKind
{
    /// <summary>
    /// A background program's priority class was lowered.
    /// </summary>
    Priority,

    /// <summary>
    /// A background program was put in efficiency mode (EcoQoS).
    /// </summary>
    EfficiencyMode,

    /// <summary>
    /// A background program was kept on the efficiency cores with CPU sets.
    /// </summary>
    EfficiencyCores,

    /// <summary>
    /// A running service set to start when needed was stopped.
    /// </summary>
    Service
}
