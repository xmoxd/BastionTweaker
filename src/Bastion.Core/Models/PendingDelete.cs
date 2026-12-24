namespace Bastion.Core.Models;

/// <summary>
/// A path the user asked to delete at the next sign-in, kept in Bastion's trusted data
/// folder. The installed sign-in task deletes it with every rule checked again.
/// </summary>
public sealed class PendingDelete
{
    #region Properties
    public required string Id { get; init; }

    public required string Path { get; init; }

    public DateTimeOffset RequestedAt { get; init; }
    #endregion
}
