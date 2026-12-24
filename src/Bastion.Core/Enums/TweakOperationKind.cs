namespace Bastion.Core.Enums;

/// <summary>
/// The only kinds of change a tweak can make. Everything else about a tweak is data in
/// the catalog.
/// </summary>
public enum TweakOperationKind
{
    /// <summary>
    /// One registry value, written, or removed to go back to Windows' default.
    /// </summary>
    RegistryValue,

    /// <summary>
    /// A power setting Windows changes through powercfg, such as the hibernation file type.
    /// </summary>
    PowerSetting,

    /// <summary>
    /// A scheduled task turned on or off.
    /// </summary>
    ScheduledTask,

    /// <summary>
    /// A Windows optional feature turned on or off.
    /// </summary>
    OptionalFeature
}
