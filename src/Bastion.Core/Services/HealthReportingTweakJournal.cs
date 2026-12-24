using Bastion.Core.Enums;
using Bastion.Core.Interfaces;
using Bastion.Core.Models;

namespace Bastion.Core.Services;

/// <summary>
/// Keeps tweak changes in the journal it wraps and asks for a health snapshot after each.
/// </summary>
public sealed class HealthReportingTweakJournal : ITweakJournal
{
    #region Fields
    private readonly ITweakJournal inner;
    private readonly HealthSnapshotScheduler scheduler;
    #endregion

    public HealthReportingTweakJournal(ITweakJournal inner, HealthSnapshotScheduler scheduler)
    {
        this.inner = inner;
        this.scheduler = scheduler;
    }

    #region Interface Implementations
    public void Write(TweakChange change)
    {
        inner.Write(change);
        scheduler.Report(new HealthCause { Trigger = HealthTrigger.Tweak, Subject = change.TweakId, TurnedOn = change.TurnedOn });
    }

    public IReadOnlyList<TweakChange> ReadAll()
    {
        return inner.ReadAll();
    }
    #endregion
}
