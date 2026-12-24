using Bastion.Core.Enums;

namespace Bastion.Core.Models;

/// <summary>
/// One graphics recommendation from the catalog. Text may hold placeholders such as
/// {display} or {highest} that the advisor's values fill.
/// </summary>
public sealed class GraphicsRule
{
    #region Properties
    public required string Id { get; init; }

    public GraphicsCondition Condition { get; init; }

    public bool RequiresNvidia { get; init; }

    public required string Title { get; init; }

    public required string Now { get; init; }

    public required string Suggested { get; init; }

    public required string Reason { get; init; }

    /// <summary>
    /// The reason used instead on a card that runs Frame Generation, when given.
    /// </summary>
    public string? ReasonWithFrameGeneration { get; init; }

    /// <summary>
    /// Added to the reason for a laptop's built-in display.
    /// </summary>
    public string? BuiltInNote { get; init; }

    public AdviceConfidence Confidence { get; init; }

    public AdviceConfidence? ConfidenceWithFrameGeneration { get; init; }

    public GraphicsAction Action { get; init; }

    public string? SettingsUri { get; init; }

    /// <summary>
    /// For DriverOlderThan: the age in days past which the driver counts as old.
    /// </summary>
    public int? Days { get; init; }

    public List<GraphicsSource> Sources { get; init; } = [];
    #endregion
}
