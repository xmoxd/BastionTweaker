using Bastion.Core.Enums;

namespace Bastion.Core.Models;

/// <summary>
/// One game session, repair, move or Recycle Bin action in History.
/// </summary>
public sealed class ActivityRecord
{
    #region Properties
    public required string Id { get; init; }

    public required ActivityKind Kind { get; init; }

    public required DateTimeOffset At { get; init; }

    public GameSessionSummary? Session { get; init; }

    /// <summary>
    /// The file or folder moved, or the game whose session was repaired.
    /// </summary>
    public string? Path { get; init; }

    public string? Destination { get; init; }

    public long Bytes { get; init; }

    public int FileCount { get; init; }

    /// <summary>
    /// How many changes a repair put back.
    /// </summary>
    public int Restored { get; init; }
    #endregion
}
