using Bastion.Core.Enums;

namespace Bastion.Core.Models;

/// <summary>
/// The record of one move to another drive.
/// </summary>
public sealed class MoveResult
{
    #region Properties
    public required MoveOutcome Outcome { get; init; }

    public MoveRefusal Refusal { get; init; }

    public required string SourcePath { get; init; }

    /// <summary>
    /// Where the copy is, or would have been.
    /// </summary>
    public string DestinationPath { get; init; } = string.Empty;

    /// <summary>
    /// The entry the refusal or failure is about, when there is one.
    /// </summary>
    public string? ProblemPath { get; init; }

    /// <summary>
    /// Windows' own words for a failure, when there are some.
    /// </summary>
    public string? Detail { get; init; }

    public long BytesMoved { get; init; }

    public long FileCount { get; init; }

    /// <summary>
    /// Bytes the copy needs, and bytes free on the destination drive, for a space refusal.
    /// </summary>
    public long BytesNeeded { get; init; }

    public long BytesFree { get; init; }

    public DateTimeOffset StartedAt { get; init; }

    public DateTimeOffset FinishedAt { get; init; }
    #endregion
}
