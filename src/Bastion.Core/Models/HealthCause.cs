using Bastion.Core.Enums;

namespace Bastion.Core.Models;

/// <summary>
/// The change a snapshot follows, kept with it so the Health page can say what happened:
/// how much a clean freed, which tweak changed, how many startup apps were turned off or
/// which service got a new start type. Changes made close together share one snapshot, so
/// a cause can count more than one change; a detail the changes do not share stays empty.
/// </summary>
public sealed class HealthCause
{
    #region Properties
    public required HealthTrigger Trigger { get; init; }

    /// <summary>
    /// How many changes the snapshot follows.
    /// </summary>
    public int Count { get; init; } = 1;

    /// <summary>
    /// The tweak's identifier, the startup app's name or the service's display name, when
    /// every change was to the same one.
    /// </summary>
    public string? Subject { get; init; }

    /// <summary>
    /// Whether the tweaks or startup apps were turned on or off, when every change went the
    /// same way.
    /// </summary>
    public bool? TurnedOn { get; init; }

    /// <summary>
    /// The start type a service was given, when every change set the same one.
    /// </summary>
    public ServiceStartType? StartType { get; init; }

    /// <summary>
    /// The space the cleans freed, in bytes.
    /// </summary>
    public long? BytesFreed { get; init; }
    #endregion

    #region Public Methods
    /// <summary>
    /// This cause and a later change of the same kind as one cause.
    /// </summary>
    public HealthCause Merge(HealthCause later)
    {
        return new HealthCause
        {
            Trigger = Trigger,
            Count = Count + later.Count,
            Subject = string.Equals(Subject, later.Subject, StringComparison.Ordinal) ? Subject : null,
            TurnedOn = TurnedOn == later.TurnedOn ? TurnedOn : null,
            StartType = StartType == later.StartType ? StartType : null,
            BytesFreed = BytesFreed == null && later.BytesFreed == null ? null : (BytesFreed ?? 0) + (later.BytesFreed ?? 0)
        };
    }
    #endregion
}
