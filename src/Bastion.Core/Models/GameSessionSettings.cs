using Bastion.Core.Enums;

namespace Bastion.Core.Models;

/// <summary>
/// The person's choices for game sessions.
/// </summary>
public sealed record GameSessionSettings
{
    #region Constants
    public const int DefaultRestoreAfterSeconds = 120;
    #endregion

    #region Properties
    public GameSessionMode Mode { get; init; } = GameSessionMode.Off;

    /// <summary>
    /// How long the game may be in the background before everything is put back.
    /// </summary>
    public int RestoreAfterSeconds { get; init; } = DefaultRestoreAfterSeconds;

    public bool HoldBackPrograms { get; init; } = true;

    public bool UseEfficiencyCores { get; init; } = true;

    public bool PauseScans { get; init; } = true;

    /// <summary>
    /// Off by default: stopping services is the one action that reaches outside the
    /// person's own programs.
    /// </summary>
    public bool StopManualServices { get; init; }

    /// <summary>
    /// Full paths of game programs the person added.
    /// </summary>
    public IReadOnlyList<string> AddedGames { get; init; } = [];

    /// <summary>
    /// Programs, by full path or file name, held back for the whole session even when quiet.
    /// </summary>
    public IReadOnlyList<string> AlwaysHoldBack { get; init; } = [];

    /// <summary>
    /// Programs, by full path or file name, never held back however busy they get.
    /// </summary>
    public IReadOnlyList<string> NeverHoldBack { get; init; } = [];

    /// <summary>
    /// Programs, by file name, asked to close when a session starts. Each was confirmed by
    /// the person when added.
    /// </summary>
    public IReadOnlyList<string> CloseApps { get; init; } = [];
    #endregion
}
