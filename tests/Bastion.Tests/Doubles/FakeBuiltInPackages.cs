using Bastion.Core.Interfaces;
using Bastion.Core.Models;

namespace Bastion.Tests.Doubles;

/// <summary>
/// Built-in app packages in memory. Removing takes a package off the list unless a test
/// makes it fail or stay; registering puts back the package whose manifest it was. Each
/// call is recorded; nothing reaches Windows.
/// </summary>
public sealed class FakeBuiltInPackages : IBuiltInPackageSystem, IRestorePointCreator
{
    #region Constants
    private const string ManifestName = @"\AppxManifest.xml";
    #endregion

    #region Fields
    private readonly List<BuiltInPackage> packages;
    private readonly Dictionary<string, BuiltInPackage> registrable = new Dictionary<string, BuiltInPackage>(StringComparer.OrdinalIgnoreCase);
    #endregion

    #region Properties
    /// <summary>
    /// Package names whose removal Windows refuses with this reason.
    /// </summary>
    public Dictionary<string, string> Refusals { get; } = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);

    /// <summary>
    /// Package names Windows reports removed but keeps.
    /// </summary>
    public HashSet<string> Stubborn { get; } = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

    /// <summary>
    /// Install folders whose files Windows deleted, so they have no manifest.
    /// </summary>
    public HashSet<string> DeletedFolders { get; } = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

    public string? RestorePointRefusal { get; set; }

    public List<string> RestorePoints { get; } = [];

    public List<string> Removed { get; } = [];

    public List<string> Registered { get; } = [];
    #endregion

    public FakeBuiltInPackages(params BuiltInPackage[] packages)
    {
        this.packages = [.. packages];
    }

    #region Public Methods
    public void Add(BuiltInPackage package)
    {
        packages.Add(package);
    }

    public IReadOnlyList<BuiltInPackage> ReadAll(IReadOnlySet<string> packageNames)
    {
        return packages.Where(package => packageNames.Contains(package.PackageName)).ToList();
    }

    public Task RemoveAsync(BuiltInPackage package, CancellationToken cancellationToken)
    {
        Removed.Add(package.PackageName);

        if (Refusals.TryGetValue(package.PackageName, out string? reason))
            throw new InvalidOperationException(reason);

        if (Stubborn.Contains(package.PackageName))
            return Task.CompletedTask;

        packages.RemoveAll(candidate => string.Equals(candidate.PackageName, package.PackageName, StringComparison.OrdinalIgnoreCase));

        if (package.InstallLocation != null)
            registrable[package.InstallLocation + ManifestName] = package;

        return Task.CompletedTask;
    }

    public string? FindManifest(string? installLocation)
    {
        if (string.IsNullOrEmpty(installLocation) || DeletedFolders.Contains(installLocation))
            return null;

        return installLocation + ManifestName;
    }

    public Task RegisterAsync(string manifestPath, CancellationToken cancellationToken)
    {
        Registered.Add(manifestPath);

        if (registrable.Remove(manifestPath, out BuiltInPackage? package))
            packages.Add(package with { IsProvisioned = false });

        return Task.CompletedTask;
    }

    public Task CreateAsync(string description, CancellationToken cancellationToken)
    {
        if (RestorePointRefusal != null)
            throw new InvalidOperationException(RestorePointRefusal);

        RestorePoints.Add(description);
        return Task.CompletedTask;
    }
    #endregion
}
