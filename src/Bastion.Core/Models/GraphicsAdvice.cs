using Bastion.Core.Enums;

namespace Bastion.Core.Models;

/// <summary>
/// A recommendation that applies to this PC: the rule and the values for its placeholders.
/// </summary>
public sealed class GraphicsAdvice
{
    #region Properties
    public required GraphicsRule Rule { get; init; }

    public AdviceConfidence Confidence { get; init; }

    public required string Reason { get; init; }

    /// <summary>
    /// True when the current value could not be read, so the page says "Not read".
    /// </summary>
    public bool NowNotRead { get; init; }

    public Dictionary<string, string> Values { get; init; } = new Dictionary<string, string>(StringComparer.Ordinal);
    #endregion
}
