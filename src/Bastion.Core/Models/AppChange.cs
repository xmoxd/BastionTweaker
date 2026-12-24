using Bastion.Core.Enums;

namespace Bastion.Core.Models;

/// <summary>
/// An app Bastion uninstalled. Uninstalls can't be undone, so this is a record only.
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

    public DateTimeOffset RemovedAt { get; init; }
    #endregion
}
