namespace Bastion.Core.Models;

/// <summary>
/// The session running now and everything it changed so far, kept in protected storage so a
/// crash or restart during the session is repaired at the next start.
/// </summary>
public sealed class ActiveSession
{
    #region Properties
    public required string Id { get; init; }

    public required string GameName { get; init; }

    public required string GamePath { get; init; }

    public int GameProcessId { get; init; }

    public long GameStartTime { get; init; }

    public required DateTimeOffset StartedAt { get; init; }

    /// <summary>
    /// True while Bastion's own automatic scans wait for the session to end.
    /// </summary>
    public bool ScansPaused { get; init; }

    public List<SessionChange> Changes { get; init; } = [];

    /// <summary>
    /// The busiest background programs so far, for the Session active card.
    /// </summary>
    public List<ProgramUsage> Busiest { get; set; } = [];

    public List<string> ClosedApps { get; init; } = [];
    #endregion
}
