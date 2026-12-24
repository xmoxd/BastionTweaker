using Bastion.Core.Enums;
using Bastion.Core.Interfaces;
using Bastion.Core.Models;
using Bastion.Tests.Doubles;
using Bastion.Tests.Fixtures;
using Bastion.Windows.Apps;

namespace Bastion.Tests.Apps;

/// <summary>
/// Apps come from the Uninstall keys and the user's packages, and an app was last used
/// when a program in its folder last ran, as the Prefetch folder records it.
/// </summary>
public sealed class InstalledAppSourceTests : IDisposable
{
    #region Static Fields
    private static readonly DateTimeOffset now = new DateTimeOffset(2026, 12, 18, 12, 0, 0, TimeSpan.Zero);
    #endregion

    #region Fields
    private readonly TemporaryFolder folder = new TemporaryFolder();
    private readonly FixedTimeProvider clock = new FixedTimeProvider(now);
    #endregion

    #region Public Methods
    [Fact]
    public void PrefetchGivesTheLatestRunOfAnyOfThePrograms()
    {
        string prefetch = folder.CreateFolder("Prefetch");
        Run(prefetch, "STUDIO.EXE-1A2B3C4D.pf", now.AddDays(-30));
        Run(prefetch, "STUDIO.EXE-99887766.pf", now.AddDays(-2));
        Run(prefetch, "VIEWER.EXE-0F0F0F0F.pf", now.AddDays(-10));
        PrefetchRunHistory history = new PrefetchRunHistory(prefetch, clock);

        Assert.Equal(now.AddDays(-2), history.LastRunOf(["studio.exe", "viewer.exe"]));
        Assert.Equal(now.AddDays(-10), history.LastRunOf(["Viewer.exe"]));
        Assert.Null(history.LastRunOf(["other.exe"]));
    }

    [Fact]
    public void AMissingPrefetchFolderKnowsNoRuns()
    {
        PrefetchRunHistory history = new PrefetchRunHistory(folder.PathOf("NoPrefetch"), clock);

        Assert.Null(history.LastRunOf(["studio.exe"]));
    }

    [Fact]
    public void DesktopAndStoreAppsAreListedWithTheirLastUse()
    {
        string install = folder.CreateFolder(@"Apps\Contoso Studio");
        folder.CreateFile(@"Apps\Contoso Studio\studio.exe", 16);
        folder.CreateFile(@"Apps\Contoso Studio\unins000.exe", 16);
        string prefetch = folder.CreateFolder("Prefetch");
        Run(prefetch, "STUDIO.EXE-1A2B3C4D.pf", now.AddDays(-3));
        Run(prefetch, "UNINS000.EXE-1A2B3C4D.pf", now.AddDays(-1));
        UninstallEntry studio = new UninstallEntry { KeyName = "Studio", DisplayName = "Contoso Studio", InstallLocation = install, UninstallString = "\"" + install + "\\unins000.exe\"" };
        UninstallEntry viewer = new UninstallEntry { KeyName = "Viewer", DisplayName = "Contoso Viewer", UninstallString = "MsiExec.exe /X{0}" };
        InstalledApp notes = new InstalledApp { Id = "Store:Contoso.Notes_abc", Name = "Contoso Notes", Kind = AppKind.Store };
        WindowsInstalledAppSource source = new WindowsInstalledAppSource(new FixedUninstallRegistry(studio, viewer), new FixedStorePackages(notes), new PrefetchRunHistory(prefetch, clock));

        IReadOnlyList<InstalledApp> apps = source.ReadAll();

        Assert.Equal(["Contoso Studio", "Contoso Viewer", "Contoso Notes"], apps.Select(app => app.Name));
        Assert.Equal(now.AddDays(-3), apps[0].LastUsed);
        Assert.Null(apps[1].LastUsed);
        Assert.Null(apps[2].LastUsed);
    }
    #endregion

    #region Interface Implementations
    void IDisposable.Dispose()
    {
        ((IDisposable)folder).Dispose();
    }
    #endregion

    #region Static Methods
    private static void Run(string prefetch, string fileName, DateTimeOffset time)
    {
        string path = Path.Combine(prefetch, fileName);
        File.WriteAllBytes(path, [0]);
        File.SetLastWriteTimeUtc(path, time.UtcDateTime);
    }
    #endregion

    private sealed class FixedUninstallRegistry(params UninstallEntry[] entries) : IUninstallRegistry
    {
        public IReadOnlyList<UninstallEntry> ReadAll()
        {
            return entries;
        }
    }

    private sealed class FixedStorePackages(params InstalledApp[] apps) : IStorePackageSource
    {
        public IReadOnlyList<InstalledApp> ReadAll()
        {
            return apps;
        }
    }
}
