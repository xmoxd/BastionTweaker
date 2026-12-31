using System.Globalization;
using System.Runtime.InteropServices;
using Bastion.App.Enums;
using Bastion.App.SampleData;
using Bastion.App.Services;
using Bastion.App.Views;
using Bastion.Catalog;
using Bastion.Core.Enums;
using Bastion.Core.Interfaces;
using Bastion.Core.Models;
using Bastion.Core.Services;
using Bastion.Presentation.Constants;
using Bastion.Presentation.Enums;
using Bastion.Presentation.Interfaces;
using Bastion.Presentation.Services;
using Bastion.Presentation.ViewModels;
using Bastion.Vault.Crypto;
using Bastion.Vault.Enums;
using Bastion.Vault.Interfaces;
using Bastion.Vault.Services;
using Bastion.Windows.Apps;
using Bastion.Windows.AutoScan;
using Bastion.Windows.Diagnostics;
using Bastion.Windows.Hosting;
using Bastion.Windows.Install;
using Bastion.Windows.Processes;
using Bastion.Windows.Secrets;
using Bastion.Windows.Security;
using CommunityToolkit.Mvvm.Messaging;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.UI.Dispatching;
using Microsoft.UI.Windowing;
using Microsoft.UI.Xaml;
using Microsoft.Windows.AppLifecycle;
using Windows.ApplicationModel.Activation;

namespace Bastion.App;

/// <summary>
/// Composes the app's services and opens the shell window. Pages are created by the
/// frame, so they take their view models from <see cref="GetService{T}"/>.
/// </summary>
public partial class App : Application
{
    #region Constants
    /// <summary>
    /// One copy of Bastion runs at a time; a second one hands its launch to the first. Sample
    /// data mode has its own key, so it never reaches a real copy.
    /// </summary>
    private const string InstanceKey = "BastionTweaker";
    private const string SampleInstanceKey = "BastionTweaker-Sample";
    private const string TrayIconFile = @"Assets\Bastion.ico";
    #endregion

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
    /// <summary>
    /// How often, in vault ticks, Bastion looks for an automatic scan's result to keep in
    /// Notification history.
    /// </summary>
    private const int ScanImportTicks = 60;
    private static int vaultTicks;
    #endregion

    #region Fields
    private ShellWindow? shellWindow;
    private DispatcherQueueTimer? vaultTimer;
    private CloseSignal? closeSignal;
    private NotifyIcon? trayIcon;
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
        collection.AddBastionNotifications();
        collection.AddBastionUpdates();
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
        collection.AddSingleton<BuiltInAppsViewModel>();
        collection.AddSingleton<TweaksViewModel>();
        collection.AddSingleton<GamingViewModel>();
        collection.AddSingleton<GraphicsViewModel>();
        collection.AddSingleton<MemoryViewModel>();
        collection.AddSingleton<HealthViewModel>();
        collection.AddSingleton<UnlockViewModel>();
        collection.AddSingleton<HistoryViewModel>();
        collection.AddSingleton<VaultViewModel>();
        collection.AddSingleton<SubscriptionsViewModel>();
        collection.AddSingleton<PersonalSummaryViewModel>();
        collection.AddSingleton<SettingsViewModel>();
        collection.AddSingleton(launch);
        collection.AddSingleton(provider => new BackgroundMode(provider.GetRequiredService<ISettingsStore>(), !isSampleData));
        collection.AddSingleton<NotificationCenter>();
        collection.AddSingleton<INotificationActionRunner, NotificationActionRunner>();
        collection.AddSingleton<NotificationHistoryViewModel>();
        collection.AddSingleton<NotificationCardHost>();
        collection.AddSingleton(provider => ActivatorUtilities.CreateInstance<UpdateCenter>(provider, UpdateCenter.RunningVersion()));
        collection.AddSingleton<UpdatesViewModel>();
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

    /// <summary>
    /// Takes the single-copy key, or hands this launch to the copy that has it and returns
    /// false. The running copy may then bring its window forward.
    /// </summary>
    private static bool TakeMainInstance()
    {
        AppInstance main = AppInstance.FindOrRegisterForKey(isSampleData ? SampleInstanceKey : InstanceKey);

        if (main.IsCurrent)
        {
            main.Activated += OnRedirected;
            return true;
        }

        AppActivationArguments arguments = AppInstance.GetCurrent().GetActivatedEventArgs();
        ForegroundRights.Allow(main.ProcessId);
        // Waited for off the UI thread, which the hand-over must not block.
        Task.Run(async () => await main.RedirectActivationToAsync(arguments)).GetAwaiter().GetResult();
        return false;
    }

    /// <summary>
    /// The icon by the clock. Without it closing the window quits, as there would be no
    /// way back to a hidden window.
    /// </summary>
    private void StartTray()
    {
        if (!GetService<BackgroundMode>().IsAvailable)
            return;

        try
        {
            trayIcon = NotifyIcon.Create(Path.Join(AppContext.BaseDirectory, TrayIconFile), GetService<ILocalizedStrings>().GetString(StringKeys.TrayTip), TrayMenu, OnTrayChosen);
            trayIcon.Opened += OnTrayOpened;
            trayIcon.Show();
        }
        catch (InvalidOperationException)
        {
            trayIcon = null;
        }
    }

    /// <summary>
    /// Bastion's own notifications: cards on the UI thread in the window's theme, the rest
    /// as Windows notifications, and the last automatic scan's result in history.
    /// </summary>
    private void StartNotifications(ShellWindow window)
    {
        NotificationCenter center = GetService<NotificationCenter>();
        GetService<NotificationCardHost>().Attach(window.DispatcherQueue, () => (window.Content as FrameworkElement)?.ActualTheme ?? ElementTheme.Default, () => window.Content?.XamlRoot?.RasterizationScale ?? 1d);
        center.ToastRequested += OnToastRequested;
        center.Changed += OnNotificationsChanged;
        ImportScanSummary();
        UpdateTrayTip();
        GetService<UpdateCenter>().InstallStarted += OnInstallStarted;
    }

    private void UpdateTrayTip()
    {
        ILocalizedStrings strings = GetService<ILocalizedStrings>();
        int unread = GetService<NotificationCenter>().UnreadCount;
        trayIcon?.SetTip(unread > 0 ? string.Format(CultureInfo.CurrentCulture, strings.GetString(StringKeys.TrayTipUnread), unread) : strings.GetString(StringKeys.TrayTip));
    }

    private IReadOnlyList<TrayMenuItem> TrayMenu()
    {
        ILocalizedStrings strings = GetService<ILocalizedStrings>();
        bool isUnlocked = GetService<VaultViewModel>().IsUnlocked;
        string unread = GetService<NotificationHistoryViewModel>().UnreadText;
        string notifications = strings.GetString(StringKeys.TrayNotifications) + (unread.Length > 0 ? "\t" + unread : string.Empty);

        return
        [
            new TrayMenuItem((int)TrayCommand.Open, strings.GetString(StringKeys.TrayOpen), true, true),
            TrayMenuItem.Separator,
            new TrayMenuItem((int)TrayCommand.LockVault, strings.GetString(StringKeys.TrayLockVault), isUnlocked, false),
            new TrayMenuItem((int)TrayCommand.ScanNow, strings.GetString(StringKeys.TrayScanNow), true, false),
            new TrayMenuItem((int)TrayCommand.CheckForUpdates, strings.GetString(StringKeys.TrayCheckForUpdates), !GetService<UpdateCenter>().IsBusy, false),
            new TrayMenuItem((int)TrayCommand.Notifications, notifications, true, false),
            TrayMenuItem.Separator,
            new TrayMenuItem((int)TrayCommand.Settings, strings.GetString(StringKeys.TraySettings), true, false),
            new TrayMenuItem((int)TrayCommand.Quit, strings.GetString(StringKeys.TrayQuit), true, false)
        ];
    }

    /// <summary>
    /// The window goes to the notification area: the vault locks when that is chosen, and
    /// the first time the person is told Bastion is still running.
    /// </summary>
    private void HideToTray()
    {
        BackgroundMode mode = GetService<BackgroundMode>();
        VaultViewModel vault = GetService<VaultViewModel>();
        NotificationCenter center = GetService<NotificationCenter>();
        ILocalizedStrings strings = GetService<ILocalizedStrings>();
        shellWindow?.HideToTray();

        if (mode.LocksVaultWhenHidden() && vault.IsUnlocked)
        {
            vault.LockFor(VaultLockReason.Hidden);
            center.Post(NotificationSources.VaultLockedWhenHidden(strings));
        }

        if (mode.TakeFirstHideNotice())
            center.Post(NotificationSources.StillRunning(strings));
    }

    /// <summary>
    /// Keeps the last automatic scan's result in history once; the source key stops a
    /// second copy.
    /// </summary>
    private static void ImportScanSummary()
    {
        try
        {
            AutoScanSummary? summary = GetService<IAutoScanSummaryStore>().Load();
            NotificationRecord? record = NotificationSources.ScanFinished(summary, GetService<TimeProvider>().GetLocalNow(), GetService<ILocalizedStrings>());

            if (record != null)
                GetService<NotificationCenter>().Post(record);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
        }
    }

    private void Quit()
    {
        GetService<BackgroundMode>().Quit();
        shellWindow?.Close();
    }
    #endregion

    #region Override Methods
    protected override void OnLaunched(Microsoft.UI.Xaml.LaunchActivatedEventArgs args)
    {
        if (!TakeMainInstance())
        {
            Exit();
            return;
        }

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
        StartTray();
        StartNotifications(shellWindow);
        shellWindow.AppWindow.Closing += OnShellClosing;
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

        // The sign-in task starts Bastion in the notification area, without the window.
        if (!launch.StartsHidden || trayIcon == null)
            shellWindow.Activate();

        if (isSampleData)
            SampleNotifications.PostCards(GetServiceProvider(), Environment.GetCommandLineArgs());
    }
    #endregion

    #region Event Handlers
    private static void OnVaultTick(DispatcherQueueTimer sender, object args)
    {
        GetService<VaultViewModel>().Tick();
        GetService<NotificationCenter>().Tick();
        vaultTicks++;

        if (vaultTicks % ScanImportTicks == 0)
        {
            ImportScanSummary();
            CheckForUpdatesWhenDue();
        }
    }

    /// <summary>
    /// The daily update check. A settings file that cannot be read waits for the next minute.
    /// </summary>
    private static async void CheckForUpdatesWhenDue()
    {
        try
        {
            await GetService<UpdateCenter>().TickAsync();
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
        }
    }

    /// <summary>
    /// The checked setup program runs now and asks Bastion to close; quitting at once lets
    /// it install without waiting, and it opens Bastion again afterwards.
    /// </summary>
    private void OnInstallStarted(object? sender, EventArgs e)
    {
        Quit();
    }

    /// <summary>
    /// A plain Windows notification, with its first action as a button when that opens a
    /// page. A copy that is not installed may have no notification identity, and then
    /// nothing shows; history still has it.
    /// </summary>
    private static void OnToastRequested(object? sender, NotificationRecord record)
    {
        NotificationAction? page = record.Actions.FirstOrDefault(action => action.Command == NotificationCommand.OpenPage);

        try
        {
            if (page == null)
                ToastNotifier.Show(record.Title, record.Body);
            else
                ToastNotifier.Show(record.Title, record.Body, page.Text, LaunchRequest.Scheme + page.Argument);
        }
        catch (Exception exception) when (exception is COMException or ArgumentException or InvalidOperationException or UnauthorizedAccessException)
        {
        }
    }

    private void OnNotificationsChanged(object? sender, EventArgs e)
    {
        UpdateTrayTip();
    }

    /// <summary>
    /// Closing the window locks the vault, which wipes its keys and clears a secret still
    /// on the clipboard.
    /// </summary>
    private void OnShellClosed(object sender, WindowEventArgs args)
    {
        GetService<NotificationCardHost>().CloseAll();
        ((IDisposable?)trayIcon)?.Dispose();
        trayIcon = null;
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
        window?.DispatcherQueue.TryEnqueue(Quit);
    }

    /// <summary>
    /// The person closed the window: it hides to the notification area unless they chose
    /// Quit Bastion, Keep running in the notification area is off, or there is no icon.
    /// </summary>
    private void OnShellClosing(AppWindow sender, AppWindowClosingEventArgs args)
    {
        if (trayIcon == null || GetService<BackgroundMode>().Decide() == WindowCloseAction.Quit)
            return;

        args.Cancel = true;
        HideToTray();
    }

    private void OnTrayOpened(object? sender, EventArgs e)
    {
        shellWindow?.Bring(null, null);
    }

    private void OnTrayChosen(int id)
    {
        switch ((TrayCommand)id)
        {
            case TrayCommand.Open:
                shellWindow?.Bring(null, null);
                break;
            case TrayCommand.LockVault:
                GetService<VaultViewModel>().LockFor(VaultLockReason.LockNow);
                break;
            case TrayCommand.ScanNow:
                shellWindow?.Bring(AppPage.Clean, NavigationParameters.StartScan);
                break;
            case TrayCommand.Notifications:
                shellWindow?.Bring(null, null);
                shellWindow?.OpenNotifications();
                break;
            case TrayCommand.CheckForUpdates:
                shellWindow?.Bring(AppPage.Settings, null);
                GetService<UpdatesViewModel>().StartCheck();
                break;
            case TrayCommand.Settings:
                shellWindow?.Bring(AppPage.Settings, null);
                break;
            case TrayCommand.Quit:
                Quit();
                break;
        }
    }

    /// <summary>
    /// A second copy handed over its launch, on a pool thread. Its command line is read as
    /// a first launch's is; the sign-in task's start changes nothing while Bastion runs.
    /// </summary>
    private static void OnRedirected(object? sender, AppActivationArguments args)
    {
        LaunchRequest request = args.Data switch
        {
            IProtocolActivatedEventArgs protocol => LaunchRequest.Parse([LaunchRequest.LinkSwitch, protocol.Uri.OriginalString]),
            ILaunchActivatedEventArgs launched => LaunchRequest.ParseCommandLine(launched.Arguments),
            _ => LaunchRequest.Parse([])
        };

        if (request.StartsHidden || Current is not App app || app.shellWindow is not ShellWindow window)
            return;

        window.DispatcherQueue.TryEnqueue(() => window.Bring(request.Page, null));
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
