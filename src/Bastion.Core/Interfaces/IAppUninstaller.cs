using Bastion.Core.Models;

namespace Bastion.Core.Interfaces;

/// <summary>
/// Removes an app: a desktop app with its own uninstaller, which the user follows; a
/// Store app for the current user only.
/// </summary>
public interface IAppUninstaller
{
    /// <summary>
    /// Returns when the uninstaller has closed. Throws <see cref="InvalidOperationException"/>
    /// with Windows' reason when it can't be run.
    /// </summary>
    public Task UninstallAsync(InstalledApp app, CancellationToken cancellationToken);
}
