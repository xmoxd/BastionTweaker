using Bastion.Core.Enums;
using Bastion.Core.Interfaces;
using Bastion.Core.Models;

namespace Bastion.Core.Services;

/// <summary>
/// Keeps service changes in the journal it wraps and asks for a health snapshot after each,
/// with the new start type when the change set one.
/// </summary>
public sealed class HealthReportingServiceJournal : IServiceJournal
{
    #region Fields
    private readonly IServiceJournal inner;
    private readonly HealthSnapshotScheduler scheduler;
    #endregion

    public HealthReportingServiceJournal(IServiceJournal inner, HealthSnapshotScheduler scheduler)
    {
        this.inner = inner;
        this.scheduler = scheduler;
    }

    #region Interface Implementations
    public void Write(ServiceChange change)
    {
        inner.Write(change);
        ServiceStartType? startType = change.Kind == ServiceChangeKind.StartType ? change.StartType : null;
        scheduler.Report(new HealthCause { Trigger = HealthTrigger.Service, Subject = change.DisplayName, StartType = startType });
    }

    public IReadOnlyList<ServiceChange> ReadAll()
    {
        return inner.ReadAll();
    }
    #endregion
}
