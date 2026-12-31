using Bastion.Core.Enums;
using Bastion.Core.Interfaces;
using Bastion.Core.Models;
using Bastion.Core.Services;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace Bastion.App.SampleData;

/// <summary>
/// Sample data mode, started with --sample-data: every page shows a fictional PC (Contoso,
/// Fabrikam, a user named alex) for screenshots and demos.
///
/// Flow: the app's real services are registered → every source that reads or changes the
/// machine is replaced with an in-memory one → Bastion's data folder is replaced with an
/// empty folder of its own → a few changes are made through the real managers so History,
/// the tweak banner and Home have something to show. Nothing on the PC is read for display
/// or changed, and the folder is removed when the window closes.
/// </summary>
public static class SampleDataMode
{
    #region Constants
    public const string Switch = "--sample-data";
    #endregion

    #region Static Fields
    private static readonly string[] resetTweaks = ["privacy.advertising-id", "annoyances.tips-notifications", "annoyances.suggested-apps"];
    private static readonly string[] appliedTweaks = ["file-explorer.file-name-extensions", "privacy.activity-history", "performance.game-bar-recording"];
    #endregion

    #region Static Methods
    public static bool IsRequested(IReadOnlyList<string> arguments)
    {
        return arguments.Any(argument => string.Equals(argument, Switch, StringComparison.OrdinalIgnoreCase));
    }

    /// <summary>
    /// Replaces every machine source with the fictional PC's. Call after the app's own
    /// registrations.
    /// </summary>
    public static void Use(IServiceCollection services)
    {
        SampleDataFolder folder = new SampleDataFolder();
        Replace<IAppDataFolder>(services, folder);
        SamplePersonalData.Use(services, folder);

        SampleRegistry registry = new SampleRegistry();
        Replace<IRegistryAccess>(services, registry);

        SampleWindows windows = new SampleWindows();
        Replace<IWindowsVersionSource>(services, windows);
        Replace<IDesktopUser>(services, windows);
        Replace<ISystemFileSettings>(services, windows);
        Replace<IPowerSettings>(services, windows);
        Replace<IOptionalFeatures>(services, windows);
        Replace<IScheduledTaskService>(services, windows);

        SampleMachineFacts facts = new SampleMachineFacts();
        Replace<IDriveSummaryProvider>(services, facts);
        Replace<IProcessCounter>(services, facts);
        Replace<IHardwareInventory>(services, facts);

        Replace<IStartupSource>(services, new SampleStartupSource());

        SampleHealth health = new SampleHealth(Environment.GetCommandLineArgs());
        services.AddSingleton(health);
        Replace<IBootTimeSource>(services, health);
        Replace<IMachineMemory>(services, health);
        Replace<IMemorySystem>(services, new SampleMemory());

        SampleServiceHost serviceHost = new SampleServiceHost();
        Replace<IServiceSource>(services, serviceHost);
        Replace<IServiceController>(services, serviceHost);

        SampleLocations locations = new SampleLocations();
        Replace<IStorageLocationsProvider>(services, locations);
        Replace<IAutomaticExclusionSource>(services, locations);

        services.AddSingleton<SampleAppHost>();
        ReplaceWith<IInstalledAppSource, SampleAppHost>(services);
        ReplaceWith<IAppUninstaller, SampleAppHost>(services);
        services.AddSingleton<SampleBuiltInApps>();
        ReplaceWith<IBuiltInPackageSystem, SampleBuiltInApps>(services);
        ReplaceWith<IRestorePointCreator, SampleBuiltInApps>(services);
        services.AddSingleton<SampleCleaningEngine>();
        ReplaceWith<ICleaningEngine, SampleCleaningEngine>(services);
        services.AddSingleton<SampleUnlockMachine>();
        ReplaceWith<IHolderFinder, SampleUnlockMachine>(services);
        ReplaceWith<IUnlockFileSystem, SampleUnlockMachine>(services);
        services.AddSingleton<SampleLargeFiles>();
        ReplaceWith<ILargeFileScanner, SampleLargeFiles>(services);
        ReplaceWith<IFileMover, SampleLargeFiles>(services);
        ReplaceWith<ILargeFileBoundariesSource, SampleLargeFiles>(services);
        services.AddSingleton<SampleInstall>();
        ReplaceWith<IInstallLocation, SampleInstall>(services);
        ReplaceWith<IAutoScanScheduler, SampleInstall>(services);
        ReplaceWith<ISignInStart, SampleInstall>(services);
        services.AddSingleton<SampleUpdates>();
        ReplaceWith<IReleaseSource, SampleUpdates>(services);
        ReplaceWith<IUpdateDownloader, SampleUpdates>(services);
        ReplaceWith<ISetupLauncher, SampleUpdates>(services);
        Replace<IGraphicsInventorySource>(services, new SampleGraphics());
        services.AddSingleton<SampleGameMachine>();
        ReplaceWith<IGameProcessSystem, SampleGameMachine>(services);
        ReplaceWith<IForegroundWatcher, SampleGameMachine>(services);
        ReplaceWith<ICpuTopology, SampleGameMachine>(services);
        ReplaceWith<IActiveSessionStore, SampleGameMachine>(services);
        ReplaceWith<IAppCloser, SampleGameMachine>(services);
        ReplaceWith<ISecurityProductSource, SampleGameMachine>(services);
        ReplaceWith<IGameLibrary, SampleGameMachine>(services);

        services.AddSingleton(registry);
    }

    /// <summary>
    /// Makes the changes History shows, through the same managers the pages use: three
    /// tweaks that Windows then puts back, three that stay on, a startup entry turned off,
    /// a service set to start when needed, and older records of a clean, an uninstalled
    /// app, two removed built-in apps (one back after an update) and a deleted file.
    /// </summary>
    public static async Task SeedAsync(IServiceProvider services, CancellationToken cancellationToken)
    {
        TimeProvider time = services.GetRequiredService<TimeProvider>();
        DateTimeOffset now = time.GetUtcNow();
        SampleRegistry registry = services.GetRequiredService<SampleRegistry>();
        TweakManager tweaks = services.GetRequiredService<TweakManager>();
        Dictionary<string, RegistryValueData> beforeReset = registry.Capture();

        foreach (string tweakId in resetTweaks)
            await tweaks.TurnOnAsync(tweakId, cancellationToken);

        registry.Restore(beforeReset);

        foreach (string tweakId in appliedTweaks)
            await tweaks.TurnOnAsync(tweakId, cancellationToken);

        await services.GetRequiredService<StartupManager>().SetEnabledAsync(StartupEntry.CreateId(StartupLocation.RegistryCurrentUser, "Northwind Music"), false, cancellationToken);
        await services.GetRequiredService<ServiceManager>().SetStartTypeAsync("ContosoUpdate", ServiceStartType.Manual, cancellationToken);
        services.GetRequiredService<ICleanJournal>().Write(PastClean(now.AddDays(-3)));
        services.GetRequiredService<IAppJournal>().Write(new AppChange { Id = Guid.NewGuid().ToString("N"), AppId = "Desktop:Machine64:Litware Toolbar", Name = "Litware Toolbar", Publisher = "Litware, Inc.", Version = "2.1.0", Kind = AppKind.Desktop, RemovedAt = now.AddDays(-9) });
        services.GetRequiredService<IAppJournal>().Write(BuiltInRemoval(SampleBuiltInApps.RemovedMovies, "Movies & TV", now.AddDays(-20)));
        services.GetRequiredService<IAppJournal>().Write(BuiltInRemoval(SampleBuiltInApps.ReturnedWeather, "Weather", now.AddDays(-60)));
        services.GetRequiredService<IUnlockJournal>().Write(new UnlockChange { Id = Guid.NewGuid().ToString("N"), Kind = UnlockChangeKind.Deleted, Subject = @"C:\Users\alex\Downloads\fabrikam-setup-old.exe", ChangedAt = now.AddDays(-1) });
        services.GetRequiredService<IExclusionStore>().Add(@"C:\Users\alex\source\repos\Fabrikam.Mobile");
        ISettingsStore settingsStore = services.GetRequiredService<ISettingsStore>();
        // Checked for updates a little while ago, so the daily check does not put a card
        // up during a sample session; Check for updates still shows a newer version.
        settingsStore.Save(settingsStore.Load() with { Gaming = SampleGameMachine.Settings(), LastUpdateCheck = now.AddHours(-2) });
        services.GetRequiredService<IActivityJournal>().Write(SampleGameMachine.LastSession(now));
        services.GetRequiredService<SampleHealth>().Seed(services.GetRequiredService<IHealthSnapshotStore>(), now);
        SampleNotifications.Seed(services, now);
        await SamplePersonalData.SeedAsync(services, Environment.GetCommandLineArgs(), cancellationToken);
    }

    /// <summary>
    /// Removes the sample session's own data folder.
    /// </summary>
    public static void CleanUp(IServiceProvider services)
    {
        if (services.GetRequiredService<IAppDataFolder>() is SampleDataFolder folder)
            folder.Remove();
    }

    private static CleanRun PastClean(DateTimeOffset at)
    {
        const long bytes = 4_617_089_843L;
        CleanDeletion deletion = new CleanDeletion { Path = @"C:\Users\alex\AppData\Local\Temp", Kind = CleanItemKind.TemporaryEntry, Removed = true, FileCount = 9_412, BytesFreed = bytes };
        return new CleanRun { Id = Guid.NewGuid().ToString("N"), Mode = CleanMode.Apply, Outcome = CleanOutcome.Completed, StartedAt = at.AddMinutes(-2), FinishedAt = at, Deleted = [deletion], BytesFreed = bytes };
    }

    private static AppChange BuiltInRemoval(BuiltInPackage package, string name, DateTimeOffset at)
    {
        return new AppChange
        {
            Id = Guid.NewGuid().ToString("N"),
            AppId = "BuiltIn:" + package.PackageName,
            Name = name,
            Publisher = package.Publisher,
            Version = package.Version,
            Kind = AppKind.BuiltIn,
            RemovedAt = at,
            PackageFamilyName = package.FamilyName,
            InstallLocation = package.InstallLocation
        };
    }

    private static void Replace<TService>(IServiceCollection services, TService instance) where TService : class
    {
        services.RemoveAll<TService>();
        services.AddSingleton(instance);
    }

    private static void ReplaceWith<TService, TSample>(IServiceCollection services) where TService : class where TSample : class, TService
    {
        services.RemoveAll<TService>();
        services.AddSingleton<TService>(provider => provider.GetRequiredService<TSample>());
    }
    #endregion
}
