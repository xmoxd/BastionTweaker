using System.Globalization;
using Bastion.App.SampleData;
using Bastion.App.Services;
using Bastion.App.Views;
using Bastion.Catalog;
using Bastion.Core.Enums;
using Bastion.Core.Interfaces;
using Bastion.Core.Services;
using Bastion.Presentation.Constants;
using Bastion.Presentation.Interfaces;
using Bastion.Presentation.Services;
using Bastion.Presentation.ViewModels;
using Bastion.Vault.Crypto;
using Bastion.Vault.Interfaces;
using Bastion.Vault.Services;
using Bastion.Windows.Apps;
using Bastion.Windows.Diagnostics;
using Bastion.Windows.Hosting;
using Bastion.Windows.Install;
using Bastion.Windows.Processes;
using Bastion.Windows.Secrets;
using Bastion.Windows.Security;
using CommunityToolkit.Mvvm.Messaging;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.UI.Dispatching;
using Microsoft.UI.Xaml;

namespace Bastion.App;

/// <summary>
/// Composes the app's services and opens the shell window. Pages are created by the
/// frame, so they take their view models from <see cref="GetService{T}"/>.
/// </summary>
public partial class App : Application
{
    #region Static Fields
    private static ServiceProvider? services;
    /// <summary>
    /// Started from a bastion-tweaker: link, only the page it names counts: no other
    /// argument, sample data mode included.
    /// </summary>
    private static readonly LaunchRequest launch = LaunchRequest.Parse(Environment.GetCommandLineArgs().Skip(1).ToList());
    private static readonly bool isSampleData = !launch.IsLink && SampleDataMode.IsRequested(Environment.GetCommandLineArgs());
    private static readonly TimeSpan vaultTickInterval = TimeSpan.FromSeconds(1);
    /// <summary>
    /// How long the app waits after a change before its health snapshot, so changes made
    /// together share one.
    /// </summary>
    private static readonly TimeSpan healthSnapshotDelay = TimeSpan.FromSeconds(5);
    private static readonly string dataFolderPath = Path.Join(Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData), TrustedDataFolder.ProductFolderName);
    #endregion

    #region Fields
    private ShellWindow? shellWindow;
    private DispatcherQueueTimer? vaultTimer;
    private CloseSignal? closeSignal;
    #endregion

    public App()
    {
        InitializeComponent();
        CrashRecorder.Install(this, dataFolderPath);

        // The file list the installed agent is checked against before automatic scans are
        // set up, read before anything can change the files next to the app.
        IntegrityManifest.CaptureRunningApp();
        services = ConfigureServices();
        CrashRecorder.RecordProblemsWith(GetService<ICrashReports>().RecordProblem);
    }

    #region Private Methods
    /// <summary>
    /// Creates or checks Bastion's data folder before anything reads from it, and stops
    /// with the reason when an account other than administrators can change it.
    /// </summary>
    private static bool CheckTrustedData()
    {
        if (GetService<IAppDataFolder>() is not TrustedDataFolder folder)
            return true;

        try
        {
            folder.CheckNow();
            return true;
        }
        catch (TrustedStorageException exception)
        {
            ILocalizedStrings strings = GetService<ILocalizedStrings>();
            string message = string.Format(CultureInfo.CurrentCulture, strings.GetString(StringKeys.AppTrustedStorageText), exception.FolderPath, exception.Reason);
            StartupProblem.Show(strings.GetString(StringKeys.AppTrustedStorageTitle), message);
            return false;
        }
    }

    private static ServiceProvider ConfigureServices()
    {
        ServiceCollection collection = new ServiceCollection();

        // The app is where a data file that cannot be read is set aside and the person told.
        collection.AddSingleton<IDataResetLog>(new DataResetLog(true));
        collection.AddSingleton<ICrashReports>(provider => new CrashReportFiles(provider.GetRequiredService<IAppDataFolder>(), TimeProvider.System));
        collection.AddSingleton<OptionalFeatureRunner>();
        collection.AddSingleton<DispatcherUiDispatcher>();
        collection.AddSingleton<IUiDispatcher>(provider => provider.GetRequiredService<DispatcherUiDispatcher>());
        collection.AddSingleton<StartupNoticesViewModel>();
        collection.AddSingleton<ILocalizedStrings, ResourceLoaderStrings>();
        collection.AddSingleton<ICatalogSource, EmbeddedCatalogSource>();
        collection.AddSingleton<IElevationService, ElevationService>();
        collection.AddSingleton<NavigationService>();
        collection.AddSingleton<INavigationService>(provider => provider.GetRequiredService<NavigationService>());
        collection.AddSingleton<IMessenger>(WeakReferenceMessenger.Default);
        collection.AddSingleton<IDialogService, DialogService>();
        collection.AddSingleton<UserRightsLauncher>();
        collection.AddSingleton<IShellLauncher, ShellLauncher>();
        collection.AddBastionStorageScan();
        collection.AddBastionCleaning(AppContext.BaseDirectory);
        collection.AddBastionMachine();
        collection.AddBastionStartup();
        collection.AddBastionServices();
        collection.AddBastionApps();
        collection.AddBastionTweaks();
        collection.AddBastionUnlock();
        collection.AddBastionAutoScan();
        collection.AddBastionPersonal();
        collection.AddBastionLargeFiles();
        collection.AddBastionGaming();
        collection.AddBastionGraphics();
        collection.AddBastionHealthSnapshots(healthSnapshotDelay);
        collection.AddSingleton(provider => new VaultStore(provider.GetRequiredService<IVaultStorage>(), provider.GetRequiredService<TimeProvider>(), KdfCalibrator.Calibrate));
        collection.AddSingleton<VaultLock>();
        collection.AddSingleton<WindowsClipboard>();
        collection.AddSingleton<IClipboardAccess>(provider => provider.GetRequiredService<WindowsClipboard>());
        collection.AddSingleton<ITextClipboard>(provider => provider.GetRequiredService<WindowsClipboard>());
        collection.AddSingleton<ClipboardClearer>();
        collection.AddSingleton(provider => new VaultPlatformService(ScanRoots(provider), provider.GetRequiredService<IHelloSigner>(), !isSampleData));
        collection.AddSingleton<IVaultPlatform>(provider => provider.GetRequiredService<VaultPlatformService>());
        collection.AddSingleton<ReminderPublisher>();
        collection.AddSingleton<HistoryReader>();
        collection.AddSingleton<ISuggestionSource, SuggestionCounter>();
        collection.AddSingleton<IElevatedAgentRunner, NotElevatedAgentRunner>();
        collection.AddSingleton<ProgramIconReader>();
        collection.AddSingleton<ExecutableIconLoader>();
        collection.AddSingleton<IFolderPicker, FolderPickerService>();
        collection.AddSingleton<IThemeService, ThemeService>();
        collection.AddSingleton<AccentContrastService>();

        collection.AddSingleton<ShellViewModel>();
        collection.AddSingleton<HomeViewModel>();
        collection.AddSingleton<CleanViewModel>();
        collection.AddSingleton<LargeFilesViewModel>();
        collection.AddSingleton<StartupViewModel>();
        collection.AddSingleton<ServicesViewModel>();
        collection.AddSingleton<AppsViewModel>();
        collection.AddSingleton<TweaksViewModel>();
        collection.AddSingleton<GamingViewModel>();
        collection.AddSingleton<GraphicsViewModel>();
        collection.AddSingleton<HealthViewModel>();
        collection.AddSingleton<UnlockViewModel>();
        collection.AddSingleton<HistoryViewModel>();
        collection.AddSingleton<VaultViewModel>();
        collection.AddSingleton<SubscriptionsViewModel>();
        collection.AddSingleton<PersonalSummaryViewModel>();
        collection.AddSingleton<SettingsViewModel>();
        collection.AddSingleton(launch);
        collection.AddSingleton<ShellWindow>();

        if (isSampleData)
            SampleDataMode.Use(collection);

        return collection.BuildServiceProvider(new ServiceProviderOptions { ValidateOnBuild = true, ValidateScopes = true });
    }

    /// <summary>
    /// Connects the vault to the window: the clipboard and Windows' lock events need the UI
    /// thread, and a one-second timer counts down waits and locks after the idle time.
    /// </summary>
    private void StartVault(ShellWindow window)
    {
        DispatcherQueue queue = window.DispatcherQueue;
        GetService<WindowsClipboard>().Attach(queue);
        GetService<VaultPlatformService>().Attach(window);
        VaultEditorViewModel.Post = action => queue.TryEnqueue(() => action());
        // Created now so it hears Windows lock and sleep even before the page opens.
        GetService<VaultViewModel>();
        vaultTimer = queue.CreateTimer();
        vaultTimer.Interval = vaultTickInterval;
        vaultTimer.Tick += OnVaultTick;
        vaultTimer.Start();
        window.Closed += OnShellClosed;
    }
    #endregion

    #region Override Methods
    protected override void OnLaunched(LaunchActivatedEventArgs args)
    {
        if (!CheckTrustedData())
        {
            Exit();
            return;
        }

        if (isSampleData)
        {
            Task.Run(() => SampleDataMode.SeedAsync(GetServiceProvider(), CancellationToken.None)).GetAwaiter().GetResult();
        }

        OptionalFeatureRunner features = GetService<OptionalFeatureRunner>();

        if (!isSampleData)
            _ = features.RunAsync(OptionalFeature.AutomaticScans, RefreshScheduledTasksAsync, CancellationToken.None);

        AccentContrastService accent = GetService<AccentContrastService>();
        accent.Start(Resources);
        shellWindow = GetService<ShellWindow>();
        GetService<DispatcherUiDispatcher>().Attach(shellWindow.DispatcherQueue);
        GetService<IThemeService>().Apply(GetService<ISettingsStore>().Load().Theme);

        if (shellWindow.Content is FrameworkElement root)
            accent.Attach(root);

        StartVault(shellWindow);
        // Each optional part starts on its own: one that fails is recorded and shown at the
        // top of the window, and the rest of Bastion carries on without it.
        // After the sample changes, which are not changes of this PC.
        _ = features.RunAsync(OptionalFeature.HealthSnapshots, () => Task.Run(GetService<HealthSnapshotScheduler>().Start), CancellationToken.None);
        // On the UI thread, which has the message loop the foreground watcher needs.
        features.Run(OptionalFeature.GameSessions, GetService<GameSessionModeManager>().StartForApp);

        if (isSampleData)
        {
            shellWindow.Closed += OnSampleWindowClosed;
            _ = GetService<UnlockViewModel>().InspectAsync(SampleUnlockMachine.HeldFile);
        }

        // The setup program and the uninstaller ask Bastion to close before they change its
        // files; closing the window then ends a game session and locks the vault as usual.
        if (!isSampleData)
            closeSignal = CloseSignal.Listen(OnCloseRequested);

        shellWindow.Activate();
    }
    #endregion

    #region Event Handlers
    private static void OnVaultTick(DispatcherQueueTimer sender, object args)
    {
        GetService<VaultViewModel>().Tick();
    }

    /// <summary>
    /// Closing the window locks the vault, which wipes its keys and clears a secret still
    /// on the clipboard.
    /// </summary>
    private void OnShellClosed(object sender, WindowEventArgs args)
    {
        ((IDisposable?)closeSignal)?.Dispose();
        vaultTimer?.Stop();
        GetService<DispatcherUiDispatcher>().Detach();
        GetService<GameSessionModeManager>().Host.StopSessions();
        GetService<HealthSnapshotScheduler>().Flush();
        GetService<HealthSnapshotScheduler>().Dispose();
        GetService<VaultViewModel>().Dispose();
        GetService<ClipboardClearer>().Dispose();
        GetService<VaultPlatformService>().Dispose();
    }

    private void OnCloseRequested()
    {
        ShellWindow? window = shellWindow;
        window?.DispatcherQueue.TryEnqueue(window.Close);
    }

    private static void OnSampleWindowClosed(object sender, WindowEventArgs args)
    {
        SampleDataMode.CleanUp(GetServiceProvider());
    }
    #endregion

    #region Static Methods
    /// <summary>
    /// An update leaves the old tasks in place; rewriting them points them at this build's
    /// programs. A failure leaves them as they were and is tried again next start; the
    /// optional-feature runner records anything else and shows it.
    /// </summary>
    private static Task RefreshScheduledTasksAsync()
    {
        return Task.Run(() =>
        {
            try
            {
                GetService<AutoScanManager>().RefreshTasks();
            }
            catch (Exception exception) when (exception is InvalidOperationException or UnauthorizedAccessException or IOException)
            {
            }
        });
    }

    /// <summary>
    /// The folders the exposed-secrets scan looks in: the desktop user's Desktop,
    /// Documents and Downloads, or the sample folders in sample data mode.
    /// </summary>
    private static Func<IReadOnlyList<string>> ScanRoots(IServiceProvider provider)
    {
        IScanFileSource source = provider.GetRequiredService<IScanFileSource>();
        return source switch
        {
            WindowsScanFileSource windows => windows.Roots,
            SampleScanSource sample => sample.Roots,
            _ => () => []
        };
    }

    private static ServiceProvider GetServiceProvider()
    {
        return services ?? throw new InvalidOperationException("The app's services are not ready yet.");
    }

    public static T GetService<T>() where T : notnull
    {
        if (services == null)
            throw new InvalidOperationException("The app's services are not ready yet.");

        return services.GetRequiredService<T>();
    }
    #endregion
}
