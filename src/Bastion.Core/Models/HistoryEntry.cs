using Bastion.Core.Enums;

namespace Bastion.Core.Models;

/// <summary>
/// One change in History, with the journal record it came from: exactly one of Clean,
/// Startup, Service, App, Tweak and Unlock is set, as Category says.
/// </summary>
public sealed record HistoryEntry
{
    #region Properties
    public required string Id { get; init; }

    public HistoryCategory Category { get; init; }

    public DateTimeOffset At { get; init; }

    public HistoryState State { get; init; }

    public CleanRunSummary? Clean { get; init; }

    public StartupChange? Startup { get; init; }

    public ServiceChange? Service { get; init; }

    public AppChange? App { get; init; }

    public TweakChange? Tweak { get; init; }

    public UnlockChange? Unlock { get; init; }

    public PersonalChange? Personal { get; init; }

    public ActivityRecord? Activity { get; init; }
    #endregion
}
