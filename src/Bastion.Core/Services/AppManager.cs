using Bastion.Core.Enums;
using Bastion.Core.Interfaces;
using Bastion.Core.Models;

namespace Bastion.Core.Services;

/// <summary>
/// Reads installed apps and uninstalls them. A desktop app's own uninstaller does the
/// work and may be cancelled, so the app counts as removed only when it is gone from the
/// list afterwards; only then is it journaled for History.
///
/// Flow: read the app again by id; run its uninstaller; read again; journal if gone.
/// </summary>
public sealed class AppManager
{
    #region Fields
    private readonly IInstalledAppSource source;
    private readonly IAppUninstaller uninstaller;
    private readonly IAppJournal journal;
    private readonly TimeProvider timeProvider;
    #endregion

    public AppManager(IInstalledAppSource source, IAppUninstaller uninstaller, IAppJournal journal, TimeProvider timeProvider)
    {
        this.source = source;
        this.uninstaller = uninstaller;
        this.journal = journal;
        this.timeProvider = timeProvider;
    }

    #region Public Methods
    /// <summary>
    /// Every app, sorted by name.
    /// </summary>
    public IReadOnlyList<InstalledApp> ReadAll()
    {
        return source.ReadAll()
            .OrderBy(app => app.Name, StringComparer.CurrentCultureIgnoreCase)
            .ToList();
    }

    public IReadOnlyList<AppChange> ReadChanges()
    {
        return journal.ReadAll();
    }

    public async Task<AppUninstallOutcome> UninstallAsync(string appId, CancellationToken cancellationToken)
    {
        InstalledApp? app = await Task.Run(() => Find(appId), cancellationToken);

        if (app == null)
            return new AppUninstallOutcome(AppUninstallResult.NotFound, null);

        try
        {
            await uninstaller.UninstallAsync(app, cancellationToken);
        }
        catch (InvalidOperationException exception)
        {
            return new AppUninstallOutcome(AppUninstallResult.Failed, exception.Message);
        }

        if (await Task.Run(() => Find(appId), cancellationToken) != null)
            return new AppUninstallOutcome(AppUninstallResult.StillInstalled, null);

        journal.Write(new AppChange
        {
            Id = Guid.NewGuid().ToString("N"),
            AppId = app.Id,
            Name = app.Name,
            Publisher = app.Publisher,
            Version = app.Version,
            Kind = app.Kind,
            RemovedAt = timeProvider.GetUtcNow()
        });
        return new AppUninstallOutcome(AppUninstallResult.Removed, null);
    }
    #endregion

    #region Private Methods
    private InstalledApp? Find(string appId)
    {
        return source.ReadAll().FirstOrDefault(app => string.Equals(app.Id, appId, StringComparison.OrdinalIgnoreCase));
    }
    #endregion
}
