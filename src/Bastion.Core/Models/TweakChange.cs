namespace Bastion.Core.Models;

/// <summary>
/// One tweak turned on or off, as History shows it.
/// </summary>
public sealed class TweakChange
{
    #region Properties
    public required string Id { get; init; }

    public required string TweakId { get; init; }

    public bool TurnedOn { get; init; }

    public DateTimeOffset ChangedAt { get; init; }

    /// <summary>
    /// Set when this change undid an earlier one from History.
    /// </summary>
    public string? RevertsChangeId { get; init; }
    #endregion
}
