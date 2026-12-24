using Bastion.Core.Enums;
using Bastion.Core.Interfaces;
using Bastion.Core.Models;

namespace Bastion.Core.Services;

/// <summary>
/// Keeps startup changes in the journal it wraps and asks for a health snapshot after each.
/// </summary>
public sealed class HealthReportingStartupJournal : IStartupJournal
{
    #region Fields
    private readonly IStartupJournal inner;
    private readonly HealthSnapshotScheduler scheduler;
    #endregion

    public HealthReportingStartupJournal(IStartupJournal inner, HealthSnapshotScheduler scheduler)
    {
        this.inner = inner;
        this.scheduler = scheduler;
    }

    #region Interface Implementations
    public void Write(StartupChange change)
    {
        inner.Write(change);
        scheduler.Report(new HealthCause { Trigger = HealthTrigger.Startup, Subject = change.EntryName, TurnedOn = change.IsEnabled });
    }

    public IReadOnlyList<StartupChange> ReadAll()
    {
        return inner.ReadAll();
    }
    #endregion
}
