using System.Runtime.InteropServices;
using Bastion.Core.Interfaces;
using Bastion.Core.Models;
using Windows.ApplicationModel;
using Windows.Foundation;
using Windows.Management.Deployment;

namespace Bastion.Windows.Apps;

/// <summary>
/// Built-in app packages through Windows' package manager, which needs administrator
/// rights to see and change every account's packages. Packages are matched by their exact
/// name only.
///
/// Removal first stops the package being provisioned for new accounts, then removes it
/// for every account, as Remove-AppxProvisionedPackage -Online and Remove-AppxPackage
/// -AllUsers do. Restore registers the kept manifest, as Add-AppxPackage -Register does.
/// </summary>
public sealed class WindowsBuiltInPackages : IBuiltInPackageSystem
{
    #region Constants
    private const string ManifestFileName = "AppxManifest.xml";
    #endregion

    #region Interface Implementations
    public IReadOnlyList<BuiltInPackage> ReadAll(IReadOnlySet<string> packageNames)
    {
        Dictionary<string, BuiltInPackage> found = new Dictionary<string, BuiltInPackage>(StringComparer.OrdinalIgnoreCase);

        try
        {
            PackageManager manager = new PackageManager();

            foreach (Package package in manager.FindPackages())
                Add(found, package, packageNames, false);

            foreach (Package package in manager.FindProvisionedPackages())
                Add(found, package, packageNames, true);
        }
        catch (Exception exception) when (exception is UnauthorizedAccessException or COMException)
        {
            return [.. found.Values];
        }

        return [.. found.Values];
    }

    public async Task RemoveAsync(BuiltInPackage package, CancellationToken cancellationToken)
    {
        PackageManager manager = new PackageManager();

        if (package.IsProvisioned)
            await RunAsync(manager.DeprovisionPackageForAllUsersAsync(package.FamilyName), cancellationToken);

        if (package.IsInstalled && package.FullName != null)
            await RunAsync(manager.RemovePackageAsync(package.FullName, RemovalOptions.RemoveForAllUsers), cancellationToken);
    }

    public string? FindManifest(string? installLocation)
    {
        if (string.IsNullOrEmpty(installLocation))
            return null;

        string manifest = Path.Join(installLocation, ManifestFileName);
        return File.Exists(manifest) ? manifest : null;
    }

    public Task RegisterAsync(string manifestPath, CancellationToken cancellationToken)
    {
        return RunAsync(new PackageManager().RegisterPackageAsync(new Uri(manifestPath), null, DeploymentOptions.None), cancellationToken);
    }
    #endregion

    #region Static Methods
    private static async Task RunAsync(IAsyncOperationWithProgress<DeploymentResult, DeploymentProgress> operation, CancellationToken cancellationToken)
    {
        try
        {
            DeploymentResult result = await operation.AsTask(cancellationToken);

            if (result.ExtendedErrorCode != null)
                throw new InvalidOperationException(string.IsNullOrWhiteSpace(result.ErrorText) ? result.ExtendedErrorCode.Message : result.ErrorText);
        }
        catch (COMException exception)
        {
            throw new InvalidOperationException(exception.Message, exception);
        }
    }

    /// <summary>
    /// Adds or merges one package. Resource packages are skipped; a bundle's full name is
    /// kept over its main package's, since removing the bundle removes the app.
    /// </summary>
    private static void Add(Dictionary<string, BuiltInPackage> found, Package package, IReadOnlySet<string> packageNames, bool provisioned)
    {
        try
        {
            if (package.IsResourcePackage || package.IsFramework)
                return;

            string name = package.Id.Name;

            if (!packageNames.Contains(name))
                return;

            found.TryGetValue(name, out BuiltInPackage? known);
            PackageVersion version = package.Id.Version;
            string? location = provisioned ? null : package.InstalledPath;
            bool keepFullName = !provisioned && (known?.FullName == null || package.IsBundle);
            found[name] = new BuiltInPackage
            {
                PackageName = name,
                FamilyName = package.Id.FamilyName,
                FullName = keepFullName ? package.Id.FullName : known?.FullName,
                Publisher = known?.Publisher ?? (string.IsNullOrWhiteSpace(package.PublisherDisplayName) ? null : package.PublisherDisplayName.Trim()),
                Version = known?.Version ?? $"{version.Major}.{version.Minor}.{version.Build}.{version.Revision}",
                InstallLocation = known?.InstallLocation ?? location,
                SizeBytes = known?.SizeBytes ?? FolderSize(location),
                IsInstalled = (known?.IsInstalled ?? false) || !provisioned,
                IsProvisioned = (known?.IsProvisioned ?? false) || provisioned
            };
        }
        catch (Exception exception) when (exception is UnauthorizedAccessException or COMException or IOException)
        {
            return;
        }
    }

    private static long? FolderSize(string? folder)
    {
        if (string.IsNullOrEmpty(folder) || !Directory.Exists(folder))
            return null;

        EnumerationOptions options = new EnumerationOptions { RecurseSubdirectories = true, IgnoreInaccessible = true, AttributesToSkip = FileAttributes.ReparsePoint };
        return new DirectoryInfo(folder).EnumerateFiles("*", options).Sum(file => file.Length);
    }
    #endregion
}
