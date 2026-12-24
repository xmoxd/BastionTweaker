using Bastion.Core.Enums;

namespace Bastion.Core.Models;

/// <summary>
/// One installed app, from the registry's Installed apps entries or a Store package.
/// </summary>
public sealed record InstalledApp
{
    #region Properties
    /// <summary>
    /// "Kind:Key": the registry entry's view and key name, or the package's full name.
    /// </summary>
    public required string Id { get; init; }

    public required string Name { get; init; }

    public string? Publisher { get; init; }

    public string? Version { get; init; }

    public AppKind Kind { get; init; }

    public string? InstallLocation { get; init; }

    public DateOnly? InstalledOn { get; init; }

    public long? SizeBytes { get; init; }

    /// <summary>
    /// When one of its programs last ran, or null when that cannot be told.
    /// </summary>
    public DateTimeOffset? LastUsed { get; init; }

    /// <summary>
    /// The file and resource index of its icon, as "path,index", or a Store logo's path.
    /// </summary>
    public string? IconPath { get; init; }

    /// <summary>
    /// The command that runs its own uninstaller; empty for Store packages.
    /// </summary>
    public string? UninstallCommand { get; init; }

    /// <summary>
    /// The Store package's full name; empty for desktop apps.
    /// </summary>
    public string? PackageFullName { get; init; }
    #endregion
}
