using Bastion.Core.Enums;

namespace Bastion.Core.Models;

/// <summary>
/// One journaled change to a startup entry. Nothing is ever deleted, so every change can
/// be reversed by setting the entry back to <see cref="WasEnabled"/>.
/// </summary>
public sealed class StartupChange
{
    #region Properties
    public required string Id { get; init; }

    public required string EntryId { get; init; }

    public required string EntryName { get; init; }

    public StartupLocation Location { get; init; }

    public bool WasEnabled { get; init; }

    public bool IsEnabled { get; init; }

    public DateTimeOffset ChangedAt { get; init; }

    /// <summary>
    /// The change this one reversed, when it was an undo.
    /// </summary>
    public string? RevertsChangeId { get; init; }
    #endregion
}
