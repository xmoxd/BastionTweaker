using Bastion.Core.Enums;
using Bastion.Core.Exceptions;
using Bastion.Core.Interfaces;
using Bastion.Core.Models;
using Bastion.Presentation.Interfaces;

namespace Bastion.Presentation.Services;

/// <summary>
/// Updates from the releases on GitHub, for the Updates section of Settings, the tray's
/// Check for updates line and the update cards.
///
/// Flow: once a day, when that is on, ask GitHub for the latest release → when it is newer
/// than this copy, say so on a card → only after the person chooses Install, download the
/// setup program and check its SHA-256 fingerprint → start it without its windows; it
/// closes Bastion, installs and opens Bastion again. A file that does not match is deleted
/// and a card that stays says so. Nothing is downloaded or installed without a click.
///
/// Everything here runs on the UI thread; the download reports its progress back to it.
/// </summary>
public sealed class UpdateCenter
{
    #region Static Fields
    private static readonly TimeSpan checkEvery = TimeSpan.FromDays(1);
    private static readonly TimeSpan retryAfter = TimeSpan.FromHours(1);
    private static readonly TimeSpan estimateAfter = TimeSpan.FromSeconds(2);
    #endregion

    #region Fields
    private readonly IReleaseSource source;
    private readonly IUpdateDownloader downloader;
    private readonly ISetupLauncher launcher;
    private readonly ISettingsStore settingsStore;
    private readonly NotificationCenter notifications;
    private readonly TimeProvider time;
    private readonly ILocalizedStrings strings;
    private readonly IUiDispatcher dispatcher;
    private DateTimeOffset nextAutomaticTry;
    private long downloadStarted;
    #endregion

    #region Properties
    /// <summary>
    /// This copy's version, as major.minor.build.
    /// </summary>
    public Version Current { get; }

    public UpdateState State { get; private set; }

    /// <summary>
    /// The newer release found by the last check; null when there is none.
    /// </summary>
    public ReleaseInfo? Latest { get; private set; }

    /// <summary>
    /// When GitHub last answered; null when it never has.
    /// </summary>
    public DateTimeOffset? LastChecked { get; private set; }

    public long DownloadedBytes { get; private set; }

    /// <summary>
    /// How long the rest of the download should take at the speed so far; null until that
    /// can be told.
    /// </summary>
    public TimeSpan? TimeLeft { get; private set; }

    public UpdateProblem Problem { get; private set; }

    /// <summary>
    /// The technical reason for the last problem, such as the status GitHub answered with.
    /// </summary>
    public string ProblemDetail { get; private set; } = string.Empty;

    public bool IsBusy
    {
        get
        {
            return State == UpdateState.Checking || State == UpdateState.Downloading || State == UpdateState.Installing;
        }
    }
    #endregion

    #region Events
    public event EventHandler? Changed;

    /// <summary>
    /// The setup program has started; Bastion should quit now so it can install.
    /// </summary>
    public event EventHandler? InstallStarted;
    #endregion

    public UpdateCenter(IReleaseSource source, IUpdateDownloader downloader, ISetupLauncher launcher, ISettingsStore settingsStore, NotificationCenter notifications, TimeProvider time, ILocalizedStrings strings, IUiDispatcher dispatcher, Version current)
    {
        this.source = source;
        this.downloader = downloader;
        this.launcher = launcher;
        this.settingsStore = settingsStore;
        this.notifications = notifications;
        this.time = time;
        this.strings = strings;
        this.dispatcher = dispatcher;
        Current = Normalize(current);

        DateTimeOffset lastCheck = settingsStore.Load().LastUpdateCheck;

        if (lastCheck != default)
        {
            LastChecked = lastCheck;
            State = UpdateState.UpToDate;
        }
    }

    #region Public Methods
    /// <summary>
    /// Whether the daily check should run now: it is on, a day has passed since GitHub last
    /// answered, and an hour since a check that failed.
    /// </summary>
    public bool IsCheckDue()
    {
        AppSettings settings = settingsStore.Load();
        DateTimeOffset now = time.GetUtcNow();

        if (!settings.CheckForUpdatesAutomatically || IsBusy || now < nextAutomaticTry)
            return false;

        return now - settings.LastUpdateCheck >= checkEvery;
    }

    /// <summary>
    /// Called about once a minute: runs the daily check when it is due.
    /// </summary>
    public Task TickAsync()
    {
        if (!IsCheckDue())
            return Task.CompletedTask;

        return CheckAsync(true, CancellationToken.None);
    }

    /// <summary>
    /// Asks GitHub for the latest release. The daily check puts a newer one on a card; a
    /// check the person started shows it in Settings only.
    /// </summary>
    public async Task CheckAsync(bool automatic, CancellationToken cancellationToken)
    {
        if (IsBusy)
            return;

        UpdateState before = State;
        SetState(UpdateState.Checking);

        ReleaseInfo? latest;

        try
        {
            latest = await source.GetLatestAsync(cancellationToken);
        }
        catch (UpdateException exception)
        {
            nextAutomaticTry = time.GetUtcNow() + retryAfter;
            ShowProblem(exception, UpdateState.CheckFailed);
            return;
        }
        catch (OperationCanceledException)
        {
            SetState(before);
            return;
        }

        DateTimeOffset now = time.GetUtcNow();
        bool isNewer = latest != null && Normalize(latest.Version) > Current;
        LastChecked = now;
        Latest = isNewer ? latest : null;
        SaveLastCheck(now);
        SetState(isNewer ? UpdateState.Available : UpdateState.UpToDate);

        if (isNewer && automatic && latest != null)
            notifications.Post(NotificationSources.UpdateReady(latest, strings));
    }

    /// <summary>
    /// Downloads, checks and starts the setup program for the newer release, checking for
    /// it first when that has not been done. Cancelling stops the download and deletes it.
    /// </summary>
    public async Task InstallAsync(CancellationToken cancellationToken)
    {
        if (State == UpdateState.Downloading || State == UpdateState.Installing)
            return;

        if (Latest == null)
            await CheckAsync(false, cancellationToken);

        ReleaseInfo? release = Latest;

        if (release == null)
            return;

        DownloadedBytes = 0;
        TimeLeft = null;
        downloadStarted = time.GetTimestamp();
        SetState(UpdateState.Downloading);

        string setupPath;

        try
        {
            setupPath = await downloader.DownloadAsync(release, new DispatchedProgress(this), cancellationToken);
        }
        catch (UpdateMismatchException exception)
        {
            ShowProblem(exception, UpdateState.DownloadFailed);
            notifications.Post(NotificationSources.UpdateMismatch(exception.Expected, exception.Actual, strings));
            return;
        }
        catch (UpdateException exception)
        {
            ShowProblem(exception, UpdateState.DownloadFailed);
            return;
        }
        catch (OperationCanceledException)
        {
            SetState(UpdateState.Available);
            return;
        }

        DownloadedBytes = release.Size;
        SetState(UpdateState.Installing);

        try
        {
            launcher.Start(setupPath);
        }
        catch (UpdateException exception)
        {
            ShowProblem(exception, UpdateState.DownloadFailed);
            return;
        }

        InstallStarted?.Invoke(this, EventArgs.Empty);
    }
    #endregion

    #region Private Methods
    private void ShowProblem(UpdateException exception, UpdateState state)
    {
        Problem = exception.Problem;
        ProblemDetail = exception.Message;
        SetState(state);
    }

    private void SetState(UpdateState state)
    {
        State = state;
        Changed?.Invoke(this, EventArgs.Empty);
    }

    private void SaveLastCheck(DateTimeOffset now)
    {
        try
        {
            settingsStore.Save(settingsStore.Load() with { LastUpdateCheck = now });
        }
        catch (Exception exception) when (exception is IOException || exception is UnauthorizedAccessException)
        {
            // Without the saved time the next start checks again; nothing else depends on it.
        }
    }

    private void ShowProgress(long received)
    {
        if (State != UpdateState.Downloading)
            return;

        DownloadedBytes = received;
        TimeSpan elapsed = time.GetElapsedTime(downloadStarted);
        long total = Latest?.Size ?? 0;

        if (elapsed >= estimateAfter && received > 0 && total > received)
            TimeLeft = TimeSpan.FromSeconds((total - received) / (received / elapsed.TotalSeconds));

        Changed?.Invoke(this, EventArgs.Empty);
    }
    #endregion

    #region Static Methods
    /// <summary>
    /// The version of the running Bastion.
    /// </summary>
    public static Version RunningVersion()
    {
        return typeof(UpdateCenter).Assembly.GetName().Version ?? new Version(0, 0, 0);
    }

    /// <summary>
    /// Major, minor and build only, so 0.7.0 and 0.7.0.0 are the same version.
    /// </summary>
    public static Version Normalize(Version version)
    {
        return new Version(version.Major, version.Minor, Math.Max(0, version.Build));
    }
    #endregion

    /// <summary>
    /// Brings the download's progress back to the UI thread.
    /// </summary>
    private sealed class DispatchedProgress : IProgress<long>
    {
        private readonly UpdateCenter center;

        public DispatchedProgress(UpdateCenter center)
        {
            this.center = center;
        }

        public void Report(long value)
        {
            center.dispatcher.Post(() => center.ShowProgress(value));
        }
    }
}
