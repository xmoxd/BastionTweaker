using Bastion.Core.Interfaces;
using Bastion.Core.Models;
using Bastion.Windows.Hosting;

namespace Bastion.Windows.Gaming;

/// <summary>
/// Automatic scans wait while a game session that pauses them is running. The wait follows
/// the session record: it ends when the record is removed or no longer pauses scans, with no
/// polling in between.
/// </summary>
public sealed class SessionScanPause : IScanPause
{
    #region Fields
    private readonly IActiveSessionStore store;
    private readonly IAppDataFolder appData;
    #endregion

    public SessionScanPause(IActiveSessionStore store, IAppDataFolder appData)
    {
        this.store = store;
        this.appData = appData;
    }

    #region Public Methods
    public bool IsPaused()
    {
        ActiveSession? session = store.Read();
        return session != null && session.ScansPaused;
    }

    public async Task<bool> WaitAsync(TimeSpan limit, CancellationToken cancellationToken)
    {
        using SemaphoreSlim changed = new SemaphoreSlim(0);
        using DataFileSignal signal = new DataFileSignal(appData.GetFolder(ActiveSessionStore.FolderName), ActiveSessionStore.FileName);
        signal.Changed += (sender, e) => changed.Release();

        using CancellationTokenSource deadline = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        deadline.CancelAfter(limit);

        while (IsPaused())
        {
            try
            {
                await changed.WaitAsync(deadline.Token);
            }
            catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
            {
                return !IsPaused();
            }
        }

        return true;
    }
    #endregion
}
