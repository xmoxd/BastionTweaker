namespace Bastion.Release.Models;

/// <summary>
/// A commit whose subject follows the Conventional Commits form type(scope)!: description.
/// </summary>
public sealed record ConventionalCommit
{
    #region Properties
    public required string Hash { get; init; }

    public required string Type { get; init; }

    public string? Scope { get; init; }

    public required string Description { get; init; }

    /// <summary>
    /// The subject has a ! after the type or scope, or the body has a BREAKING CHANGE footer.
    /// </summary>
    public bool IsBreaking { get; init; }
    #endregion
}
