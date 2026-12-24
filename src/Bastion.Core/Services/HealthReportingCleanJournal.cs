using Bastion.Core.Enums;
using Bastion.Core.Interfaces;
using Bastion.Core.Models;

namespace Bastion.Core.Services;

/// <summary>
/// Keeps clean records in the journal it wraps and asks for a health snapshot after each
/// clean that deleted something. Plans and runs that freed nothing are not changes.
/// </summary>
public sealed class HealthReportingCleanJournal : ICleanJournal
{
    #region Fields
    private readonly ICleanJournal inner;
    private readonly HealthSnapshotScheduler scheduler;
    #endregion

    public HealthReportingCleanJournal(ICleanJournal inner, HealthSnapshotScheduler scheduler)
    {
        this.inner = inner;
        this.scheduler = scheduler;
    }

    #region Interface Implementations
    public void Write(CleanRun run)
    {
        inner.Write(run);
        if (run.Mode == CleanMode.Apply && run.Deleted.Count > 0)
            scheduler.Report(new HealthCause { Trigger = HealthTrigger.Clean, BytesFreed = run.BytesFreed });
    }

    public IReadOnlyList<CleanRun> ReadAll()
    {
        return inner.ReadAll();
    }
    #endregion
}
