namespace Bastion.Core.Models;

/// <summary>
/// What a game session did, for the summary card and History.
/// </summary>
public sealed class GameSessionSummary
{
    #region Properties
    public required string GameName { get; init; }

    public required string GamePath { get; init; }

    public required DateTimeOffset StartedAt { get; init; }

    public required DateTimeOffset EndedAt { get; init; }

    /// <summary>
    /// The background programs the session held back, by name.
    /// </summary>
    public IReadOnlyList<string> HeldBack { get; init; } = [];

    /// <summary>
    /// The services the session stopped and started again, by name.
    /// </summary>
    public IReadOnlyList<string> StoppedServices { get; init; } = [];

    /// <summary>
    /// The busiest background programs during the session, busiest first.
    /// </summary>
    public IReadOnlyList<ProgramUsage> Busiest { get; init; } = [];

    /// <summary>
    /// How many changes could not be put back because the program had already closed; those
    /// need nothing put back.
    /// </summary>
    public int AlreadyClosed { get; init; }

    /// <summary>
    /// The programs the session asked to close, by name.
    /// </summary>
    public IReadOnlyList<string> ClosedApps { get; init; } = [];

    /// <summary>
    /// How many held-back programs were kept on the efficiency cores.
    /// </summary>
    public int OnEfficiencyCores { get; init; }

    public Bastion.Core.Enums.SessionEndReason EndReason { get; init; }

    /// <summary>
    /// When everything was put back.
    /// </summary>
    public DateTimeOffset RestoredAt { get; init; }
    #endregion
}
