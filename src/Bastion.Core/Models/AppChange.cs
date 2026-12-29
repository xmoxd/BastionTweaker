using Bastion.Core.Enums;

namespace Bastion.Core.Models;

/// <summary>
/// An app Bastion uninstalled. Uninstalls can't be undone, so this is a record only. A
/// built-in Windows app can be restored, which is kept as a change of its own with
/// <see cref="IsRestore"/> set.
/// </summary>
public sealed class AppChange
{
    #region Properties
    public required string Id { get; init; }

    public required string AppId { get; init; }

    public required string Name { get; init; }

    public string? Publisher { get; init; }

    public string? Version { get; init; }

    public AppKind Kind { get; init; }

    /// <summary>
    /// When the app was removed, or restored for a restore.
    /// </summary>
    public DateTimeOffset RemovedAt { get; init; }

    /// <summary>
    /// For a built-in app: the package family name, for its Microsoft Store page.
    /// </summary>
    public string? PackageFamilyName { get; init; }

    /// <summary>
    /// For a built-in app: the folder it was installed in, where Windows may keep its files.
    /// </summary>
    public string? InstallLocation { get; init; }

    /// <summary>
    /// True when this change brought a removed built-in app back.
    /// </summary>
    public bool IsRestore { get; init; }
    #endregion
}
