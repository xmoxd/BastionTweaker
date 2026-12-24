using Bastion.Core.Enums;

namespace Bastion.Core.Models;

/// <summary>
/// One key under an Uninstall registry key, with the values Bastion reads.
/// </summary>
public sealed record UninstallEntry
{
    #region Properties
    public required string KeyName { get; init; }

    public UninstallScope Scope { get; init; }

    public string? DisplayName { get; init; }

    public string? Publisher { get; init; }

    public string? DisplayVersion { get; init; }

    public string? InstallLocation { get; init; }

    public string? InstallDate { get; init; }

    public int? EstimatedSizeKilobytes { get; init; }

    public string? DisplayIcon { get; init; }

    public string? UninstallString { get; init; }

    public bool SystemComponent { get; init; }

    public bool NoRemove { get; init; }

    public string? ParentKeyName { get; init; }

    public string? ReleaseType { get; init; }
    #endregion
}
