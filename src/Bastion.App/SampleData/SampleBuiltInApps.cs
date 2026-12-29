using Bastion.Core.Interfaces;
using Bastion.Core.Models;

namespace Bastion.App.SampleData;

/// <summary>
/// The fictional PC's built-in Windows apps. Removing only takes an app off the list,
/// restoring puts it back, and the restore point is pretended; no real package or restore
/// point is touched. Weather is back after an update and Movies &amp; TV is removed, from the
/// journal <see cref="SampleDataMode"/> seeds.
/// </summary>
public sealed class SampleBuiltInApps : IBuiltInPackageSystem, IRestorePointCreator
{
    #region Constants
    private const long Megabyte = 1L << 20;
    private const string FolderPrefix = @"C:\Program Files\WindowsApps\";
    private const string ManifestName = @"\AppxManifest.xml";
    private const string PublisherId = "_8wekyb3d8bbwe";
    private const string Publisher = "Microsoft Corporation";
    #endregion

    #region Static Fields
    /// <summary>
    /// The app the journal says was removed and Windows no longer has, with its files kept.
    /// </summary>
    public static readonly BuiltInPackage RemovedMovies = Package("Microsoft.ZuneVideo", 58, true);

    /// <summary>
    /// The app the journal says was removed and a Windows update brought back.
    /// </summary>
    public static readonly BuiltInPackage ReturnedWeather = Package("Microsoft.BingWeather", 32, true);
    #endregion

    #region Fields
    private readonly Lock gate = new Lock();
    private readonly List<BuiltInPackage> packages =
    [
        Package("Clipchamp.Clipchamp", 64, true),
        Package("Microsoft.BingNews", 18, true),
        Package("Microsoft.MicrosoftSolitaireCollection", 220, true),
        Package("Microsoft.WindowsFeedbackHub", 41, true),
        Package("Microsoft.GamingApp", 210, true),
        Package("Microsoft.YourPhone", 280, true),
        Package("Microsoft.Todos", 74, true),
        Package("Microsoft.ZuneMusic", 96, true),
        Package("Microsoft.Copilot", 12, false),
        ReturnedWeather
    ];
    #endregion

    #region Public Methods
    public IReadOnlyList<BuiltInPackage> ReadAll(IReadOnlySet<string> packageNames)
    {
        lock (gate)
        {
            return packages.Where(package => packageNames.Contains(package.PackageName)).ToList();
        }
    }

    public Task RemoveAsync(BuiltInPackage package, CancellationToken cancellationToken)
    {
        lock (gate)
        {
            packages.RemoveAll(candidate => string.Equals(candidate.PackageName, package.PackageName, StringComparison.OrdinalIgnoreCase));
        }

        return Task.CompletedTask;
    }

    /// <summary>
    /// The sample keeps every app's files, so each folder has its manifest.
    /// </summary>
    public string? FindManifest(string? installLocation)
    {
        return string.IsNullOrEmpty(installLocation) ? null : installLocation + ManifestName;
    }

    public Task RegisterAsync(string manifestPath, CancellationToken cancellationToken)
    {
        string folder = manifestPath[..^ManifestName.Length];
        string familyName = folder[FolderPrefix.Length..];
        string name = familyName[..familyName.IndexOf('_', StringComparison.Ordinal)];

        lock (gate)
        {
            if (!packages.Any(package => string.Equals(package.PackageName, name, StringComparison.OrdinalIgnoreCase)))
                packages.Add(Package(name, 40, true));
        }

        return Task.CompletedTask;
    }

    public Task CreateAsync(string description, CancellationToken cancellationToken)
    {
        return Task.CompletedTask;
    }
    #endregion

    #region Static Methods
    private static BuiltInPackage Package(string name, long megabytes, bool installed)
    {
        string familyName = name + PublisherId;
        return new BuiltInPackage
        {
            PackageName = name,
            FamilyName = familyName,
            FullName = installed ? name + "_1.0.0.0_x64_" + PublisherId : null,
            Publisher = Publisher,
            Version = "1.0.0.0",
            InstallLocation = installed ? FolderPrefix + familyName : null,
            SizeBytes = installed ? megabytes * Megabyte : null,
            IsInstalled = installed,
            IsProvisioned = true
        };
    }
    #endregion
}
