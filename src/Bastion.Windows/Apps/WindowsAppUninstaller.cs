using System.ComponentModel;
using System.Diagnostics;
using System.Text.RegularExpressions;
using Bastion.Core.Enums;
using Bastion.Core.Interfaces;
using Bastion.Core.Models;
using Bastion.Core.Services;
using Windows.Management.Deployment;

namespace Bastion.Windows.Apps;

/// <summary>
/// Runs a desktop app's own uninstaller, shown so the user follows its steps, and waits
/// for it to close. An MSI entry that would open the installer's change screen (/I) is
/// run with /X, which removes the product. A Store app is removed for the current user
/// only.
/// </summary>
public sealed partial class WindowsAppUninstaller : IAppUninstaller
{
    #region Constants
    private const string WindowsInstaller = "msiexec";
    #endregion

    #region Public Methods
    public Task UninstallAsync(InstalledApp app, CancellationToken cancellationToken)
    {
        return app.Kind == AppKind.Store ? RemovePackageAsync(app, cancellationToken) : RunUninstallerAsync(app, cancellationToken);
    }
    #endregion

    #region Private Methods
    private static async Task RunUninstallerAsync(InstalledApp app, CancellationToken cancellationToken)
    {
        string command = app.UninstallCommand ?? throw new InvalidOperationException($"{app.Name} has no uninstaller.");
        string program = StartupCommandLine.GetExecutablePath(command) ?? throw new InvalidOperationException($"{app.Name} has no uninstaller.");
        string arguments = StartupCommandLine.GetArguments(command);

        if (string.Equals(Path.GetFileNameWithoutExtension(program), WindowsInstaller, StringComparison.OrdinalIgnoreCase))
            arguments = InstallSwitch().Replace(arguments, "$1/X$2");

        ProcessStartInfo start = new ProcessStartInfo(program, arguments) { UseShellExecute = false };

        if (Path.IsPathFullyQualified(program))
            start.WorkingDirectory = Path.GetDirectoryName(program) ?? string.Empty;

        try
        {
            using Process process = Process.Start(start) ?? throw new InvalidOperationException($"{app.Name}'s uninstaller did not start.");
            await process.WaitForExitAsync(cancellationToken);
        }
        catch (Win32Exception exception)
        {
            throw new InvalidOperationException(exception.Message, exception);
        }
    }

    private static async Task RemovePackageAsync(InstalledApp app, CancellationToken cancellationToken)
    {
        string fullName = app.PackageFullName ?? throw new InvalidOperationException($"{app.Name} has no package.");

        try
        {
            DeploymentResult result = await new PackageManager().RemovePackageAsync(fullName).AsTask(cancellationToken);

            if (result.ExtendedErrorCode != null)
                throw new InvalidOperationException(string.IsNullOrWhiteSpace(result.ErrorText) ? result.ExtendedErrorCode.Message : result.ErrorText);
        }
        catch (System.Runtime.InteropServices.COMException exception)
        {
            throw new InvalidOperationException(exception.Message, exception);
        }
    }
    #endregion

    #region Partial Methods
    [GeneratedRegex(@"(^|\s)/I(\s*\{)", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex InstallSwitch();
    #endregion
}
