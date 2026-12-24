using Bastion.Core.Enums;

namespace Bastion.Core.Models;

/// <summary>
/// One Unlock action, as History shows it. None of them can be undone.
/// </summary>
public sealed class UnlockChange
{
    #region Properties
    public required string Id { get; init; }

    public UnlockChangeKind Kind { get; init; }

    /// <summary>
    /// The program or service acted on, or the path deleted.
    /// </summary>
    public required string Subject { get; init; }

    public string? Detail { get; init; }

    public DateTimeOffset ChangedAt { get; init; }
    #endregion
}
