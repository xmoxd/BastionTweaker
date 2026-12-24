namespace Bastion.Core.Models;

/// <summary>
/// A tweak Bastion turned on, with what each of its operations found before. Kept in
/// Bastion's trusted data folder so the tweak can be undone and checked for drift.
/// </summary>
public sealed class AppliedTweak
{
    #region Properties
    public required string TweakId { get; init; }

    public DateTimeOffset AppliedAt { get; init; }

    public IReadOnlyList<TweakPreviousValue> Previous { get; init; } = [];
    #endregion
}
