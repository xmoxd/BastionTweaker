namespace Bastion.Core.Models;

/// <summary>
/// How much processor time and disk input and output one background program used during a
/// game session.
/// </summary>
public sealed class ProgramUsage
{
    #region Properties
    public required string Name { get; init; }

    public string? Path { get; init; }

    public double ProcessorSeconds { get; init; }

    /// <summary>
    /// The average share of the whole processor while the session ran, from 0 to 1.
    /// </summary>
    public double ProcessorShare { get; init; }

    public long DiskBytes { get; init; }

    /// <summary>
    /// What the session did to it, such as priority and efficiency mode; empty when it was
    /// left alone.
    /// </summary>
    public IReadOnlyList<Bastion.Core.Enums.SessionChangeKind> Changes { get; init; } = [];

    /// <summary>
    /// True when the session held the program back.
    /// </summary>
    public bool WasHeldBack { get; init; }

    /// <summary>
    /// The catalog's suggestion for the program, or null when it has none.
    /// </summary>
    public string? Suggestion { get; init; }
    #endregion
}
