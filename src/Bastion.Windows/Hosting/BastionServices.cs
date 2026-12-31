using Bastion.Catalog;
using Bastion.Core.Interfaces;
using Bastion.Core.Models;
using Bastion.Core.Services;
using Bastion.Vault.Interfaces;
using Bastion.Windows.Apps;
using Bastion.Windows.AutoScan;
using Bastion.Windows.Cleaning;
using Bastion.Windows.Gaming;
using Bastion.Windows.Graphics;
using Bastion.Windows.Health;
using Bastion.Windows.Install;
using Bastion.Windows.Machine;
using Bastion.Windows.Memory;
using Bastion.Windows.Notifications;
using Bastion.Windows.Personal;
using Bastion.Windows.Processes;
using Bastion.Windows.Secrets;
using Bastion.Windows.Security;
using Bastion.Windows.Services;
using Bastion.Windows.Settings;
using Bastion.Windows.Startup;
using Bastion.Windows.Storage;
using Bastion.Windows.Storage.LargeFiles;
using Bastion.Windows.Storage.Moving;
using Bastion.Windows.Storage.Detectors;
using Bastion.Windows.Storage.Sources;
using Bastion.Windows.Subscriptions;
using Bastion.Windows.Tweaks;
using Bastion.Windows.Unlock;
using Bastion.Windows.Updates;
using Bastion.Windows.UserFiles;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace Bastion.Windows.Hosting;

/// <summary>
/// Registers the Windows implementations the agent and the app share, so both run the
/// same scan, plan and clean. Tests replace single services after calling these.
/// </summary>
public static class BastionServices
{
    #region Static Methods
    /// <summary>
    /// Bastion's data folder under %ProgramData%, which only administrators and SYSTEM can
    /// change. Registered once; tests replace it with a fixture folder.
    /// </summary>
    public static IServiceCollection AddTrustedData(this IServiceCollection services)
    {
        services.TryAddSingleton<IElevationService, ElevationService>();
        services.TryAddSingleton<IAppDataFolder>(provider => new TrustedDataFolder(provider.GetRequiredService<IElevationService>()));
        services.AddDataResets();
        return services;
    }

    /// <summary>
    /// Where files that cannot be read are reported. The app registers its own log first,
    /// which sets such files aside; everywhere else they are refused, never written over.
    /// </summary>
    public static IServiceCollection AddDataResets(this IServiceCollection services)
    {
        services.TryAddSingleton<IDataResetLog>(new DataResetLog(false));
        return services;
    }

    /// <summary>
    /// The account signed in to the desktop, from the shell's token. Per-user changes go to it.
    /// </summary>
    public static IServiceCollection AddDesktopUser(this IServiceCollection services)
    {
        services.TryAddSingleton<IDesktopUser, ShellDesktopUser>();
        return services;
    }

    /// <summary>
    /// The storage scan: one detector per category over replaceable sources.
    /// </summary>
    public static IServiceCollection AddBastionStorageScan(this IServiceCollection services)
    {
        services.TryAddSingleton<IElevationService, ElevationService>();
        services.AddSingleton<IDiskMap, DiskMap>();
        services.AddSingleton<FolderMeasurer>();
        services.TryAddSingleton<IProcessRunner, ProcessRunner>();

        // Git is looked up once, at start-up, on PATH only.
        string? gitPath = GitExecutableLocator.Find(Environment.GetEnvironmentVariable("PATH"));
        // Git runs with the user's own rights, also when Bastion is elevated.
        services.AddSingleton<IGitRepository>(provider => new GitCommandRepository(UserRightsProcessRunner.Create(provider.GetRequiredService<IElevationService>()), gitPath));
        services.AddSingleton<IStorageLocationsProvider, WindowsStorageLocationsProvider>();
        services.AddSingleton<INuGetLocator, NuGetLocalsLocator>();
        services.AddSingleton<IComponentStoreAnalyzer, DismComponentStoreAnalyzer>();
        services.AddSingleton<IComponentStoreCleaner, DismComponentStoreCleaner>();
        services.TryAddSingleton<ISystemFileSettings, WindowsSystemFileSettings>();
        services.AddSingleton<IVirtualMachineInventory, HypervisorInventory>();
        services.AddSingleton<IInstalledGameSource, SteamGameSource>();
        services.AddSingleton<IInstalledGameSource, EpicGameSource>();
        services.AddSingleton<IInstalledGameSource, XboxGameSource>();
        services.AddSingleton<IInstalledGameSource, UninstallRegistryGameSource>();
        services.AddSingleton<IStorageDetector, NuGetCacheDetector>();
        services.AddSingleton<IStorageDetector, BuildOutputDetector>();
        services.AddSingleton<IStorageDetector, AndroidEmulatorDetector>();
        services.AddSingleton<IStorageDetector, DeveloperKitDetector>();
        services.AddSingleton<IStorageDetector, TemporaryFilesDetector>();
        services.AddSingleton<IStorageDetector, WindowsTempDetector>();
        services.AddSingleton<IStorageDetector, OtherUsersTempDetector>();
        services.AddSingleton<IStorageDetector, ComponentStoreDetector>();
        services.AddSingleton<IStorageDetector, SystemFileDetector>();
        services.AddSingleton<IStorageDetector, VirtualMachineDetector>();
        services.AddSingleton<IStorageDetector, GameInstallDetector>();
        services.AddSingleton<IStorageDetector, ProtectedFolderDetector>();
        services.TryAddSingleton<IRecycleBin, ShellRecycleBin>();
        services.TryAddSingleton<IRunningProcesses, RunningProcesses>();
        services.AddSingleton<IStorageDetector, WindowsUpdateLeftoversDetector>();
        services.AddSingleton<IStorageDetector, DeliveryOptimizationDetector>();
        services.AddSingleton<IStorageDetector, ErrorReportsDetector>();
        services.AddSingleton<IStorageDetector, ThumbnailCacheDetector>();
        services.AddSingleton<IStorageDetector, RecycleBinDetector>();
        services.AddSingleton<IStorageDetector, BrowserCacheDetector>();
        services.AddSingleton<StorageScanner>();
        return services;
    }

    /// <summary>
    /// Planning, applying and journaling cleans, and the exclusion list. The repository
    /// that holds the running program (found from <paramref name="programFolder"/>) is
    /// never planned or deleted.
    /// </summary>
    public static IServiceCollection AddBastionCleaning(this IServiceCollection services, string programFolder)
    {
        services.TryAddSingleton(TimeProvider.System);
        services.AddTrustedData();
        services.AddSingleton<ICleanPlanStore, CleanPlanStore>();
        services.AddSingleton<IComponentStoreMeasurementStore, ComponentStoreMeasurementStore>();
        services.AddSingleton<ICleanPlanner, CleanPlanner>();
        services.TryAddSingleton<IRegistryAccess, WindowsRegistryAccess>();
        services.TryAddSingleton<IWindowsCleanupRunner, CleanManagerRunner>();
        services.TryAddSingleton<IRestartDeleter, RestartDeleteScheduler>();
        services.AddSingleton<ICleanExecutor, CleanExecutor>();
        services.AddSingleton<ICleanJournal, CleanJournal>();
        services.AddSingleton<IExclusionStore, ExclusionStore>();
        services.AddSingleton<ExclusionResolver>();
        services.AddSingleton<IAutomaticExclusionSource>(provider => new RunningRepositoryExclusion(provider.GetRequiredService<IGitRepository>(), programFolder));
        services.AddSingleton<ISettingsStore, SettingsStore>();
        services.AddSingleton<ICleaningEngine, CleaningEngine>();
        return services;
    }

    /// <summary>
    /// Facts about the machine shown on the Home page: drives and running processes.
    /// </summary>
    public static IServiceCollection AddBastionMachine(this IServiceCollection services)
    {
        services.AddSingleton<IDriveSummaryProvider, DriveSummaryProvider>();
        services.AddSingleton<IProcessCounter, ProcessCounter>();
        return services;
    }

    /// <summary>
    /// Reading and changing startup entries. The host adds the <see cref="IElevatedAgentRunner"/>
    /// that hands administrator changes to an elevated agent.
    /// </summary>
    public static IServiceCollection AddBastionStartup(this IServiceCollection services)
    {
        services.TryAddSingleton(TimeProvider.System);
        services.AddTrustedData();
        services.TryAddSingleton<IElevationService, ElevationService>();
        services.TryAddSingleton<IRegistryAccess, WindowsRegistryAccess>();
        services.TryAddSingleton<IFileDescriber, VersionInfoFileDescriber>();
        services.AddSingleton<IShortcutReader, ShellShortcutReader>();
        services.TryAddSingleton<IScheduledTaskService, WindowsScheduledTaskService>();
        services.AddDesktopUser();
        // The user's Startup folder is the desktop user's, not the elevating account's.
        services.AddSingleton(provider => new StartupFolderPaths(provider.GetRequiredService<IDesktopUser>().Find()?.StartupFolder ?? string.Empty, Environment.GetFolderPath(Environment.SpecialFolder.CommonStartup)));
        services.AddSingleton<IStartupSource, RegistryRunSource>();
        services.AddSingleton<IStartupSource, StartupFolderSource>();
        services.AddSingleton<IStartupSource, ScheduledTaskSource>();
        services.AddSingleton<IStartupJournal, StartupJournal>();
        services.AddSingleton<StartupManager>();
        return services;
    }

    /// <summary>
    /// Recommendations for services and apps, and reading and changing services.
    /// </summary>
    public static IServiceCollection AddBastionServices(this IServiceCollection services)
    {
        services.TryAddSingleton(TimeProvider.System);
        services.AddTrustedData();
        services.TryAddSingleton<ICatalogSource, EmbeddedCatalogSource>();
        services.TryAddSingleton<IFileDescriber, VersionInfoFileDescriber>();
        services.TryAddSingleton<IHardwareInventory, WmiHardwareInventory>();
        services.TryAddSingleton<RecommendationEngine>();
        services.AddSingleton<IServiceSource, WindowsServiceSource>();
        services.AddSingleton<IServiceController, WindowsServiceController>();
        services.AddSingleton<IServiceJournal, ServiceJournal>();
        services.AddSingleton<ServiceManager>();
        return services;
    }

    /// <summary>
    /// Tweaks from the catalog: one handler per kind of change, the record of previous
    /// values, the journal and the measurements tweaks show.
    /// </summary>
    public static IServiceCollection AddBastionTweaks(this IServiceCollection services)
    {
        services.TryAddSingleton(TimeProvider.System);
        services.AddTrustedData();
        services.AddDesktopUser();
        services.TryAddSingleton<ICatalogSource, EmbeddedCatalogSource>();
        services.TryAddSingleton<IProcessRunner, ProcessRunner>();
        services.TryAddSingleton<IRegistryAccess, WindowsRegistryAccess>();
        services.TryAddSingleton<IScheduledTaskService, WindowsScheduledTaskService>();
        services.TryAddSingleton<ISystemFileSettings, WindowsSystemFileSettings>();
        services.TryAddSingleton<IPowerSettings, WindowsPowerSettings>();
        services.TryAddSingleton<IOptionalFeatures, DismOptionalFeatures>();
        services.TryAddSingleton<IWindowsVersionSource, WindowsVersionSource>();
        services.TryAddSingleton<ITweakMeasurements, SystemTweakMeasurements>();
        services.AddSingleton<ITweakOperationHandler, RegistryTweakHandler>();
        services.AddSingleton<ITweakOperationHandler, PowerSettingTweakHandler>();
        services.AddSingleton<ITweakOperationHandler, ScheduledTaskTweakHandler>();
        services.AddSingleton<ITweakOperationHandler, OptionalFeatureTweakHandler>();
        services.AddSingleton<ITweakStateStore, TweakStateStore>();
        services.AddSingleton<ITweakJournal, TweakJournal>();
        services.AddSingleton<TweakManager>();
        return services;
    }

    /// <summary>
    /// Unlock: finding holders, the refusal policy, deleting with the cleaner's deleter and
    /// the queue the installed sign-in task empties.
    /// </summary>
    public static IServiceCollection AddBastionUnlock(this IServiceCollection services)
    {
        services.TryAddSingleton(TimeProvider.System);
        services.AddTrustedData();
        services.TryAddSingleton<IInstallLocation, InstallLocation>();
        services.TryAddSingleton<IHolderFinder>(_ => new WindowsHolderFinder());
        services.TryAddSingleton<IUnlockFileSystem, WindowsUnlockFileSystem>();
        services.TryAddSingleton(provider => new UnlockPolicy(UnlockLocationsReader.Read(provider.GetRequiredService<IStorageLocationsProvider>(), provider.GetRequiredService<IInstallLocation>())));
        services.TryAddSingleton<IPendingDeleteStore, PendingDeleteStore>();
        services.TryAddSingleton<IUnlockJournal, UnlockJournal>();
        services.TryAddSingleton<UnlockManager>();
        return services;
    }

    /// <summary>
    /// Large files: finding the biggest files and folders and moving them to another drive,
    /// always with the desktop user's own rights. Needs the storage services.
    /// </summary>
    public static IServiceCollection AddBastionLargeFiles(this IServiceCollection services)
    {
        services.TryAddSingleton(TimeProvider.System);
        services.TryAddSingleton<IDesktopUserRights>(provider => provider.GetRequiredService<IElevationService>().IsProcessElevated() ? new DesktopUserRights() : new CurrentUserRights());
        services.TryAddSingleton<IUninstallRegistry, WindowsUninstallRegistry>();
        services.TryAddSingleton<ILargeFileBoundariesSource, LargeFileBoundariesProvider>();
        services.TryAddSingleton<ILargeFileScanner, LargeFileScanner>();
        services.TryAddSingleton<IFileMover, FileMover>();
        services.AddTrustedData();
        services.TryAddSingleton<IActivityJournal, ActivityJournal>();
        services.TryAddSingleton<LargeFileActions>();
        return services;
    }

    /// <summary>
    /// Health snapshots: the start-up time from Windows' diagnostics record, memory, running
    /// processes, startup apps and free space, kept in the protected data folder. Needs the
    /// machine facts and the startup sources.
    /// </summary>
    public static IServiceCollection AddBastionHealth(this IServiceCollection services)
    {
        services.TryAddSingleton(TimeProvider.System);
        services.AddTrustedData();
        services.TryAddSingleton<IHealthSnapshotStore, HealthSnapshotStore>();
        services.TryAddSingleton<IActivityJournal, ActivityJournal>();
        services.TryAddSingleton<IBootTimeSource, BootPerformanceSource>();
        services.TryAddSingleton<IMachineMemory, MachineMemory>();
        services.TryAddSingleton<IProcessCounter, ProcessCounter>();
        services.TryAddSingleton<IDriveSummaryProvider, DriveSummaryProvider>();
        services.TryAddSingleton(provider => new HealthRecorder(provider.GetRequiredService<IHealthSnapshotStore>(), provider.GetRequiredService<IBootTimeSource>(), provider.GetRequiredService<IProcessCounter>(), provider.GetRequiredService<IMachineMemory>(), provider.GetServices<IStartupSource>(), provider.GetRequiredService<IDriveSummaryProvider>(), provider.GetRequiredService<TimeProvider>()));
        return services;
    }

    /// <summary>
    /// Health snapshots after each clean, tweak, startup or service change: wraps the four
    /// journals registered before this call so each change asks for a snapshot. The app waits
    /// a few seconds so changes made together share one snapshot; the command line passes no
    /// wait, since its process ends soon after the change. Call after the journals are
    /// registered.
    /// </summary>
    public static IServiceCollection AddBastionHealthSnapshots(this IServiceCollection services, TimeSpan delay)
    {
        services.AddBastionHealth();
        services.TryAddSingleton(provider => new HealthSnapshotScheduler(provider.GetRequiredService<HealthRecorder>(), provider.GetRequiredService<TimeProvider>(), delay));
        Decorate<ICleanJournal>(services, (provider, inner) => new HealthReportingCleanJournal(inner, provider.GetRequiredService<HealthSnapshotScheduler>()));
        Decorate<ITweakJournal>(services, (provider, inner) => new HealthReportingTweakJournal(inner, provider.GetRequiredService<HealthSnapshotScheduler>()));
        Decorate<IStartupJournal>(services, (provider, inner) => new HealthReportingStartupJournal(inner, provider.GetRequiredService<HealthSnapshotScheduler>()));
        Decorate<IServiceJournal>(services, (provider, inner) => new HealthReportingServiceJournal(inner, provider.GetRequiredService<HealthSnapshotScheduler>()));
        return services;
    }

    /// <summary>
    /// Game sessions: the foreground watcher (Windows' out-of-process event hook only), the
    /// process changes made with limited rights, the protected session record and the host
    /// that runs one session at a time. Needs the storage scan (for the game library), the
    /// services and the activity journal from <see cref="AddBastionHealth"/>.
    /// </summary>
    public static IServiceCollection AddBastionGaming(this IServiceCollection services)
    {
        services.TryAddSingleton(TimeProvider.System);
        services.AddTrustedData();
        services.TryAddSingleton<IActivityJournal, ActivityJournal>();
        services.TryAddSingleton<IGamingCatalogSource, EmbeddedGamingCatalogSource>();
        services.TryAddSingleton<IGameLibrary, GameLibrary>();
        services.TryAddSingleton<IGameProcessSystem, WindowsGameProcessSystem>();
        services.TryAddSingleton<ICpuTopology, WindowsCpuTopology>();
        services.TryAddSingleton<IForegroundWatcher, WindowsForegroundWatcher>();
        services.TryAddSingleton<IActiveSessionStore, ActiveSessionStore>();
        services.TryAddSingleton<IAppCloser, WindowsAppCloser>();
        services.TryAddSingleton<ISecurityProductSource, SecurityCenterProducts>();
        services.TryAddSingleton<IMemorySystem, WindowsMemorySystem>();
        services.TryAddSingleton<MemoryBooster>();
        services.TryAddSingleton<GameSessionEngine>();
        services.TryAddSingleton<GameSessionHost>();
        services.TryAddSingleton<IGameSessionHost>(provider => provider.GetRequiredService<GameSessionHost>());
        services.TryAddSingleton<GameSessionModeManager>();
        return services;
    }

    /// <summary>
    /// Graphics advice: reads the cards, displays and graphics settings without changing
    /// them and matches the catalog's recommendations against them.
    /// </summary>
    public static IServiceCollection AddBastionGraphics(this IServiceCollection services)
    {
        services.TryAddSingleton(TimeProvider.System);
        services.AddDesktopUser();
        services.TryAddSingleton<IGraphicsCatalogSource, EmbeddedGraphicsCatalogSource>();
        services.TryAddSingleton<IGraphicsInventorySource, GraphicsInventoryReader>();
        services.TryAddSingleton<GraphicsAdvisor>();
        return services;
    }

    /// <summary>
    /// Installed apps: the Uninstall keys, the current user's packages, last use from
    /// Prefetch, uninstalling, the built-in Windows apps with restore points, and the
    /// journal History reads.
    /// </summary>
    public static IServiceCollection AddBastionApps(this IServiceCollection services)
    {
        services.TryAddSingleton(TimeProvider.System);
        services.AddTrustedData();
        services.TryAddSingleton<ICatalogSource, EmbeddedCatalogSource>();
        services.TryAddSingleton<IHardwareInventory, WmiHardwareInventory>();
        services.TryAddSingleton<RecommendationEngine>();
        services.TryAddSingleton<IUninstallRegistry, WindowsUninstallRegistry>();
        services.AddSingleton<IStorePackageSource, StorePackageSource>();
        services.AddSingleton<IProgramRunHistory>(provider => new PrefetchRunHistory(provider.GetRequiredService<TimeProvider>()));
        services.AddSingleton<IInstalledAppSource, WindowsInstalledAppSource>();
        services.AddSingleton<IAppUninstaller, WindowsAppUninstaller>();
        services.AddSingleton<IAppJournal, AppJournal>();
        services.AddSingleton<AppManager>();
        services.AddSingleton<IBuiltInPackageSystem, WindowsBuiltInPackages>();
        services.AddSingleton<IRestorePointCreator, SystemRestorePoints>();
        services.AddSingleton<BuiltInAppManager>();
        return services;
    }

    /// <summary>
    /// Notification history and Windows' quiet state, for Bastion's own notifications.
    /// </summary>
    public static IServiceCollection AddBastionNotifications(this IServiceCollection services)
    {
        services.AddTrustedData();
        services.AddDataResets();
        services.TryAddSingleton(TimeProvider.System);
        services.TryAddSingleton<INotificationHistoryStore, NotificationHistoryStore>();
        services.TryAddSingleton<INotificationQuietState, WindowsNotificationQuietState>();
        return services;
    }

    /// <summary>
    /// Updates from the releases on GitHub: the check, the download into Bastion's own data
    /// folder with its SHA-256 check, and the setup program's start.
    /// </summary>
    public static IServiceCollection AddBastionUpdates(this IServiceCollection services)
    {
        services.AddTrustedData();
        services.TryAddSingleton<IReleaseSource, GitHubReleaseSource>();
        services.TryAddSingleton<IUpdateDownloader, UpdateDownloader>();
        services.TryAddSingleton<ISetupLauncher, SetupLauncher>();
        return services;
    }

    /// <summary>
    /// The vault and subscriptions. Their files are always worked on with the desktop
    /// user's own rights: impersonated when Bastion is elevated, as-is when it is not.
    /// </summary>
    public static IServiceCollection AddBastionPersonal(this IServiceCollection services)
    {
        services.AddDataResets();
        services.TryAddSingleton(TimeProvider.System);
        services.TryAddSingleton<IDesktopUserRights>(provider => provider.GetRequiredService<IElevationService>().IsProcessElevated() ? new DesktopUserRights() : new CurrentUserRights());
        services.TryAddSingleton<ISubscriptionStore, ProtectedSubscriptionStore>();
        services.TryAddSingleton<IHomeRegion, WindowsHomeRegion>();
        services.TryAddSingleton<IPersonalJournal, ProtectedPersonalJournal>();
        services.TryAddSingleton<ReminderNotifier>();
        services.TryAddSingleton<IVaultStorage, WindowsVaultStorage>();
        services.TryAddSingleton<WindowsScanFileSource>();
        services.TryAddSingleton<IScanFileSource>(provider => provider.GetRequiredService<WindowsScanFileSource>());
        services.TryAddSingleton<IHelloSigner, WindowsHelloSigner>();
        return services;
    }

    /// <summary>
    /// Automatic scans: the installed folder the setup program wrote, the scheduled tasks
    /// and the last scan's summary.
    /// Call after <see cref="AddBastionCleaning"/>, <see cref="AddBastionTweaks"/> and
    /// <see cref="AddBastionUnlock"/>.
    /// </summary>
    public static IServiceCollection AddBastionAutoScan(this IServiceCollection services)
    {
        services.TryAddSingleton(TimeProvider.System);
        services.AddTrustedData();
        services.TryAddSingleton<IInstallLocation, InstallLocation>();
        services.TryAddSingleton<IAutoScanScheduler, WindowsAutoScanScheduler>();
        services.TryAddSingleton<ISignInStart, WindowsSignInStart>();
        services.TryAddSingleton<IAutoScanSummaryStore, AutoScanSummaryStore>();
        services.TryAddSingleton<IActiveSessionStore, ActiveSessionStore>();
        services.TryAddSingleton<IScanPause, SessionScanPause>();
        services.TryAddSingleton<AutoScanManager>();
        services.TryAddSingleton<AutoScanRunner>();
        services.TryAddSingleton<UserRightsLauncher>();
        return services;
    }

    /// <summary>
    /// Puts a wrapper around the last registration of a service, built the way that
    /// registration would have built it.
    /// </summary>
    private static void Decorate<TService>(IServiceCollection services, Func<IServiceProvider, TService, TService> decorate) where TService : class
    {
        ServiceDescriptor? descriptor = services.LastOrDefault(d => d.ServiceType == typeof(TService) && !d.IsKeyedService);
        if (descriptor == null)
            return;

        services.Remove(descriptor);
        services.AddSingleton<TService>(provider => decorate(provider, (TService)CreateRegistered(provider, descriptor)));
    }

    private static object CreateRegistered(IServiceProvider provider, ServiceDescriptor descriptor)
    {
        if (descriptor.ImplementationInstance != null)
            return descriptor.ImplementationInstance;
        if (descriptor.ImplementationFactory != null)
            return descriptor.ImplementationFactory(provider);
        return ActivatorUtilities.CreateInstance(provider, descriptor.ImplementationType!);
    }
    #endregion
}
