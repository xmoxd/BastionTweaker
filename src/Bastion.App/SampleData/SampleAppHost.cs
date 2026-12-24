using Bastion.Core.Enums;
using Bastion.Core.Interfaces;
using Bastion.Core.Models;

namespace Bastion.App.SampleData;

/// <summary>
/// The fictional PC's installed apps, desktop and Store. Uninstalling only takes an app
/// off the list.
/// </summary>
public sealed class SampleAppHost : IInstalledAppSource, IAppUninstaller
{
    #region Constants
    private const long Megabyte = 1L << 20;
    #endregion

    #region Fields
    private readonly Lock gate = new Lock();
    private readonly List<InstalledApp> apps;
    #endregion

    public SampleAppHost(TimeProvider timeProvider)
    {
        DateTimeOffset now = timeProvider.GetUtcNow();
        apps =
        [
            Desktop("Contoso Chat", "Contoso Ltd.", "8.4.1", 412 * Megabyte, now.AddHours(-2), new DateOnly(2025, 3, 14)),
            Desktop("Contoso Studio 2025", "Contoso Ltd.", "17.12.3", 6_840 * Megabyte, now.AddDays(-1), new DateOnly(2025, 1, 9)),
            Desktop("Fabrikam Cloud Drive", "Fabrikam, Inc.", "24.211", 286 * Megabyte, now.AddHours(-5), new DateOnly(2024, 11, 2)),
            Desktop("Fabrikam Audio Console", "Fabrikam, Inc.", "3.2.0", 154 * Megabyte, now.AddDays(-12), new DateOnly(2024, 8, 21)),
            Desktop("Northwind Music", "Northwind Traders", "1.98.2", 318 * Megabyte, now.AddDays(-3), new DateOnly(2025, 6, 30)),
            Desktop("Litware Notes", "Litware, Inc.", "5.0.7", 96 * Megabyte, now.AddDays(-40), new DateOnly(2024, 2, 17)),
            Desktop("Adventure Works Game Launcher", "Adventure Works Cycles", "2.14.0", 1_204 * Megabyte, now.AddDays(-95), new DateOnly(2023, 12, 5)),
            Desktop("Microsoft PC Manager", "Microsoft Corporation", "3.14.4.0", 188 * Megabyte, now.AddDays(-150), new DateOnly(2025, 4, 2)),
            Desktop("WireGuard", "WireGuard LLC", "0.5.3", 24 * Megabyte, now.AddDays(-7), new DateOnly(2024, 10, 11)),
            Store("Contoso Photos", "Contoso Ltd.", "2025.11.4", 742 * Megabyte, new DateOnly(2025, 9, 1)),
            Store("Fabrikam Weather", "Fabrikam, Inc.", "4.53.0", 48 * Megabyte, new DateOnly(2025, 2, 12))
        ];
    }

    #region Public Methods
    public IReadOnlyList<InstalledApp> ReadAll()
    {
        lock (gate)
        {
            return apps.ToList();
        }
    }

    public Task UninstallAsync(InstalledApp app, CancellationToken cancellationToken)
    {
        lock (gate)
        {
            apps.RemoveAll(candidate => string.Equals(candidate.Id, app.Id, StringComparison.Ordinal));
        }

        return Task.CompletedTask;
    }
    #endregion

    #region Static Methods
    private static InstalledApp Desktop(string name, string publisher, string version, long size, DateTimeOffset lastUsed, DateOnly installedOn)
    {
        return new InstalledApp { Id = "Desktop:Machine64:" + name, Name = name, Publisher = publisher, Version = version, Kind = AppKind.Desktop, SizeBytes = size, LastUsed = lastUsed, InstalledOn = installedOn, UninstallCommand = "\"C:\\Program Files\\" + name + "\\uninstall.exe\"" };
    }

    private static InstalledApp Store(string name, string publisher, string version, long size, DateOnly installedOn)
    {
        string package = name.Replace(" ", ".", StringComparison.Ordinal);
        return new InstalledApp { Id = "Store:" + package, Name = name, Publisher = publisher, Version = version, Kind = AppKind.Store, SizeBytes = size, InstalledOn = installedOn, PackageFullName = package + "_" + version + ".0_x64__8wekyb3d8bbwe" };
    }
    #endregion
}
