using Bastion.Core.Models;

namespace Bastion.Core.Interfaces;

/// <summary>
/// Windows' app packages for every account and the packages provisioned for new accounts.
/// Packages are matched by their exact name, never by a pattern.
/// </summary>
public interface IBuiltInPackageSystem
{
    /// <summary>
    /// The packages with one of these exact names that are installed for any account or
    /// provisioned, one entry per name.
    /// </summary>
    public IReadOnlyList<BuiltInPackage> ReadAll(IReadOnlySet<string> packageNames);

    /// <summary>
    /// Stops the package being provisioned for new accounts and removes it for every
    /// account. Throws <see cref="InvalidOperationException"/> with Windows' reason when
    /// Windows refuses.
    /// </summary>
    public Task RemoveAsync(BuiltInPackage package, CancellationToken cancellationToken);

    /// <summary>
    /// The package manifest still in the folder the package was installed in, or null when
    /// Windows has deleted the files.
    /// </summary>
    public string? FindManifest(string? installLocation);

    /// <summary>
    /// Registers the package again from its manifest. Throws
    /// <see cref="InvalidOperationException"/> with Windows' reason when Windows refuses.
    /// </summary>
    public Task RegisterAsync(string manifestPath, CancellationToken cancellationToken);
}
