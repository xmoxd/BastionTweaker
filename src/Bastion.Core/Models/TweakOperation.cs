using Bastion.Core.Enums;

namespace Bastion.Core.Models;

/// <summary>
/// One change a tweak makes. Which fields are used depends on <see cref="Kind"/>:
/// <list type="bullet">
/// <item>RegistryValue: Root, Target (the key path), ValueName and ValueType.</item>
/// <item>PowerSetting: Target names the setting; only hibernationFileType exists.</item>
/// <item>ScheduledTask: Target is the full task path; values are enabled or disabled.</item>
/// <item>OptionalFeature: Target is the feature name; values are enabled or disabled.</item>
/// </list>
/// Values are text. A registry DWORD is written in decimal, and an applied value may name
/// a measurement in braces, such as {pageFileMegabytes}, that is filled in when applying.
/// </summary>
public sealed class TweakOperation
{
    #region Properties
    public TweakOperationKind Kind { get; init; }

    public RegistryRoot Root { get; init; }

    public required string Target { get; init; }

    public string? ValueName { get; init; }

    public RegistryValueType ValueType { get; init; }

    /// <summary>
    /// The value the tweak sets.
    /// </summary>
    public required string Applied { get; init; }

    /// <summary>
    /// What undo sets when no previous value was recorded, or the recorded one fails its
    /// checks. Null for a registry value means removing it, which returns it to Windows'
    /// default.
    /// </summary>
    public string? Default { get; init; }

    /// <summary>
    /// The lowest and highest previous DWORD value undo will write back.
    /// </summary>
    public long? PreviousMinimum { get; init; }

    public long? PreviousMaximum { get; init; }

    /// <summary>
    /// A regular expression a previous text value must match in full to be written back.
    /// </summary>
    public string? PreviousPattern { get; init; }
    #endregion
}
