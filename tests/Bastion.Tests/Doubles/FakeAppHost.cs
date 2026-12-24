using Bastion.Core.Interfaces;
using Bastion.Core.Models;

namespace Bastion.Tests.Doubles;

/// <summary>
/// Installed apps in memory. Uninstalling removes the app, unless KeptApps names it (the
/// user cancelled its uninstaller) or FailingApps does (the uninstaller could not run).
/// Every uninstaller that was run is recorded.
/// </summary>
public sealed class FakeAppHost : IInstalledAppSource, IAppUninstaller
{
    #region Constants
    public const string RefusalMessage = "The system cannot find the file specified.";
    #endregion

    #region Fields
    private readonly List<InstalledApp> apps;
    #endregion

    #region Properties
    public List<string> Uninstalled { get; } = [];

    public HashSet<string> KeptApps { get; } = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

    public HashSet<string> FailingApps { get; } = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
    #endregion

    public FakeAppHost(params InstalledApp[] apps)
    {
        this.apps = apps.ToList();
    }

    #region Public Methods
    public IReadOnlyList<InstalledApp> ReadAll()
    {
        return apps.ToList();
    }

    public Task UninstallAsync(InstalledApp app, CancellationToken cancellationToken)
    {
        if (FailingApps.Contains(app.Id))
            throw new InvalidOperationException(RefusalMessage);

        Uninstalled.Add(app.Id);

        if (!KeptApps.Contains(app.Id))
            apps.RemoveAll(candidate => string.Equals(candidate.Id, app.Id, StringComparison.OrdinalIgnoreCase));

        return Task.CompletedTask;
    }
    #endregion
}
