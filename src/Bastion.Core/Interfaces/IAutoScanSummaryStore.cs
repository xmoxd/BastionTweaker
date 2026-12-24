using Bastion.Core.Models;

namespace Bastion.Core.Interfaces;

/// <summary>
/// Keeps the last automatic scan's summary in trusted storage for the notification.
/// </summary>
public interface IAutoScanSummaryStore
{
    public AutoScanSummary? Load();

    public void Save(AutoScanSummary summary);
}
