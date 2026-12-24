using Bastion.Core.Enums;

namespace Bastion.Core.Models;

/// <summary>
/// One change a game session made, written down before it was made, with what to put back.
/// A program is put back only when its process id and start time still match.
/// </summary>
public sealed class SessionChange
{
    #region Properties
    public required SessionChangeKind Kind { get; init; }

    public int ProcessId { get; init; }

    public long StartTime { get; init; }

    public string Name { get; init; } = string.Empty;

    public string? Path { get; init; }

    public int OriginalPriority { get; init; }

    public uint OriginalThrottleControl { get; init; }

    public uint OriginalThrottleState { get; init; }

    public IReadOnlyList<uint> OriginalCpuSets { get; init; } = [];

    public string? ServiceName { get; init; }

    public DateTimeOffset ChangedAt { get; init; }
    #endregion
}
