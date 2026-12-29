using System.Collections.ObjectModel;
using System.Globalization;
using Bastion.Core.Enums;
using Bastion.Core.Interfaces;
using Bastion.Core.Models;
using Bastion.Presentation.Constants;
using Bastion.Presentation.Interfaces;
using Bastion.Presentation.Services;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace Bastion.Presentation.ViewModels;

/// <summary>
/// The Updates section of Settings: whether this copy is up to date and when GitHub was
/// last asked, a newer release with its notes and Download and install, the download's
/// progress and steps, and the daily check's switch.
/// </summary>
public sealed partial class UpdatesViewModel : ObservableObject
{
    #region Constants
    public const string SyncGlyph = "\uE895";
    public const string DownloadGlyph = "\uE896";
    public const string WarningGlyph = "\uE7BA";
    private const int SecondsStep = 5;
    private const int MinuteSeconds = 60;
    #endregion

    #region Fields
    private readonly UpdateCenter center;
    private readonly ISettingsStore settingsStore;
    private readonly IShellLauncher shell;
    private readonly TimeProvider time;
    private readonly DisplayFormatter formatter;
    private bool isLoading;
    #endregion

    #region Bindable Properties
    [ObservableProperty]
    public partial string Title { get; set; } = string.Empty;

    [ObservableProperty]
    public partial string Detail { get; set; } = string.Empty;

    [ObservableProperty]
    public partial string Glyph { get; set; } = SyncGlyph;

    [ObservableProperty]
    public partial bool ShowCheck { get; set; }

    [ObservableProperty]
    public partial bool CanCheck { get; set; }

    [ObservableProperty]
    public partial bool ShowInstall { get; set; }

    [ObservableProperty]
    public partial string InstallText { get; set; } = string.Empty;

    [ObservableProperty]
    public partial bool ShowCancel { get; set; }

    [ObservableProperty]
    public partial bool ShowNotes { get; set; }

    [ObservableProperty]
    public partial string NotesTitle { get; set; } = string.Empty;

    [ObservableProperty]
    public partial bool ShowProgress { get; set; }

    [ObservableProperty]
    public partial double ProgressValue { get; set; }

    [ObservableProperty]
    public partial bool CheckAutomatically { get; set; }
    #endregion

    #region Properties
    public ObservableCollection<string> Highlights { get; } = [];

    public ObservableCollection<UpdateStepViewModel> Steps { get; } = [];
    #endregion

    public UpdatesViewModel(UpdateCenter center, ISettingsStore settingsStore, IShellLauncher shell, TimeProvider time, ILocalizedStrings strings)
    {
        this.center = center;
        this.settingsStore = settingsStore;
        this.shell = shell;
        this.time = time;
        formatter = new DisplayFormatter(strings);
        center.Changed += OnCenterChanged;
        Load();
    }

    #region Public Methods
    /// <summary>
    /// Reads the switch again and shows where the update is, as when the page opens.
    /// </summary>
    public void Load()
    {
        isLoading = true;
        CheckAutomatically = settingsStore.Load().CheckForUpdatesAutomatically;
        isLoading = false;
        Show();
    }

    /// <summary>
    /// What the update card's Install now does: the same as Download and install, unless a
    /// download already runs.
    /// </summary>
    public void StartInstall()
    {
        if (InstallCommand.CanExecute(null))
            InstallCommand.Execute(null);
    }

    /// <summary>
    /// What the tray's Check for updates does.
    /// </summary>
    public void StartCheck()
    {
        if (CheckCommand.CanExecute(null))
            CheckCommand.Execute(null);
    }
    #endregion

    #region Private Methods
    private void Show()
    {
        UpdateState state = center.State;
        ReleaseInfo? release = center.Latest;
        string current = center.Current.ToString(3);
        string latest = release?.Version.ToString(3) ?? string.Empty;
        bool isFailed = state == UpdateState.CheckFailed || state == UpdateState.DownloadFailed;

        ShowCheck = state == UpdateState.NotChecked || state == UpdateState.UpToDate || state == UpdateState.Checking || state == UpdateState.CheckFailed;
        CanCheck = state != UpdateState.Checking;
        ShowInstall = release != null && (state == UpdateState.Available || state == UpdateState.DownloadFailed);
        InstallText = formatter.GetString(state == UpdateState.DownloadFailed ? StringKeys.UpdatesTryAgain : StringKeys.UpdatesInstall);
        ShowCancel = state == UpdateState.Downloading;
        ShowNotes = release != null && state == UpdateState.Available;
        ShowProgress = state == UpdateState.Downloading || state == UpdateState.Installing;
        Glyph = isFailed ? WarningGlyph : state == UpdateState.Downloading || state == UpdateState.Installing ? DownloadGlyph : SyncGlyph;
        NotesTitle = formatter.Format(StringKeys.UpdatesNotesTitle, latest);

        switch (state)
        {
            case UpdateState.Checking:
                Title = formatter.GetString(StringKeys.UpdatesCheckingTitle);
                Detail = formatter.GetString(StringKeys.UpdatesCheckingDetail);
                break;
            case UpdateState.UpToDate:
                Title = formatter.Format(StringKeys.UpdatesUpToDateTitle, current);
                Detail = LastCheckedText();
                break;
            case UpdateState.Available:
                Title = formatter.Format(StringKeys.UpdatesAvailableTitle, latest);
                Detail = release == null ? string.Empty : formatter.Format(StringKeys.UpdatesAvailableDetail, current, formatter.FormatWholeSize(release.Size), formatter.FormatLongDate(release.PublishedAt));
                break;
            case UpdateState.Downloading:
                Title = formatter.Format(StringKeys.UpdatesDownloadingTitle, latest);
                Detail = DownloadText(release);
                break;
            case UpdateState.Installing:
                Title = formatter.Format(StringKeys.UpdatesInstallingTitle, latest);
                Detail = formatter.GetString(StringKeys.UpdatesInstallingDetail);
                break;
            case UpdateState.CheckFailed:
                Title = formatter.GetString(StringKeys.UpdatesCheckFailedTitle);
                Detail = formatter.Format(StringKeys.UpdatesCheckFailedDetail, ProblemText());
                break;
            case UpdateState.DownloadFailed:
                Title = formatter.GetString(center.Problem == UpdateProblem.Mismatch ? StringKeys.UpdatesMismatchTitle : StringKeys.UpdatesDownloadFailedTitle);
                Detail = center.Problem == UpdateProblem.Mismatch ? formatter.GetString(StringKeys.UpdatesMismatchDetail) : formatter.Format(StringKeys.UpdatesDownloadFailedDetail, ProblemText());
                break;
            default:
                Title = formatter.Format(StringKeys.UpdatesNotCheckedTitle, current);
                Detail = formatter.GetString(StringKeys.UpdatesNotCheckedDetail);
                break;
        }

        ShowHighlights(release);
        ShowSteps(state, latest);
        ProgressValue = release == null || release.Size <= 0 ? 0 : Math.Min(100d, center.DownloadedBytes * 100d / release.Size);
    }

    private void ShowHighlights(ReleaseInfo? release)
    {
        IReadOnlyList<string> points = release?.Highlights ?? [];

        if (Highlights.SequenceEqual(points))
            return;

        Highlights.Clear();

        foreach (string point in points)
            Highlights.Add(point);
    }

    /// <summary>
    /// Found, downloading, checking the fingerprint, installing: the check happens as the
    /// file arrives, so the steps move from downloading straight to installing.
    /// </summary>
    private void ShowSteps(UpdateState state, string latest)
    {
        int current = state == UpdateState.Installing ? 3 : 1;

        if (!ShowProgress)
        {
            Steps.Clear();
            return;
        }

        string[] texts =
        [
            formatter.Format(StringKeys.UpdatesStepFound, latest),
            formatter.GetString(StringKeys.UpdatesStepDownload),
            formatter.GetString(StringKeys.UpdatesStepCheck),
            formatter.GetString(StringKeys.UpdatesStepInstall)
        ];

        if (Steps.Count == texts.Length && Steps.Select((step, index) => step.IsCurrent == (index == current)).All(same => same))
            return;

        Steps.Clear();

        for (int index = 0; index < texts.Length; index++)
            Steps.Add(new UpdateStepViewModel(texts[index], index < current, index == current));
    }

    private string LastCheckedText()
    {
        if (center.LastChecked is not DateTimeOffset checkedAt)
            return formatter.GetString(StringKeys.UpdatesNotCheckedDetail);

        DateTimeOffset now = time.GetLocalNow();
        DateTimeOffset local = checkedAt.ToOffset(now.Offset);
        string clock = DisplayFormatter.FormatTime(local);
        string when;

        if (local.Date == now.Date)
            when = formatter.Format(StringKeys.UpdatesCheckedToday, clock);
        else if (local.Date == now.Date.AddDays(-1))
            when = formatter.Format(StringKeys.UpdatesCheckedYesterday, clock);
        else
            when = formatter.Format(StringKeys.UpdatesCheckedOn, formatter.FormatShortDate(local), clock);

        return formatter.Format(StringKeys.UpdatesLastChecked, when);
    }

    /// <summary>
    /// "48 MB of 78 MB · about 20 seconds left", rounded to five seconds and then to minutes.
    /// </summary>
    private string DownloadText(ReleaseInfo? release)
    {
        string received = formatter.FormatWholeSize(center.DownloadedBytes);
        string total = formatter.FormatWholeSize(release?.Size ?? 0);

        if (center.TimeLeft is not TimeSpan left)
            return formatter.Format(StringKeys.UpdatesDownloadingDetailNoTime, received, total);

        int seconds = (int)Math.Ceiling(left.TotalSeconds / SecondsStep) * SecondsStep;
        string remaining = seconds < MinuteSeconds ? formatter.Format(StringKeys.UpdatesSeconds, Math.Max(SecondsStep, seconds).ToString(CultureInfo.CurrentCulture)) : formatter.FormatDuration(TimeSpan.FromSeconds(seconds));
        return formatter.Format(StringKeys.UpdatesDownloadingDetail, received, total, remaining);
    }

    private string ProblemText()
    {
        return center.Problem switch
        {
            UpdateProblem.Offline => formatter.GetString(StringKeys.UpdatesProblemOffline),
            UpdateProblem.Refused => formatter.Format(StringKeys.UpdatesProblemRefused, center.ProblemDetail),
            UpdateProblem.NoFingerprint => formatter.GetString(StringKeys.UpdatesProblemNoFingerprint),
            UpdateProblem.Disk => formatter.Format(StringKeys.UpdatesProblemDisk, center.ProblemDetail),
            UpdateProblem.SetupNotStarted => formatter.Format(StringKeys.UpdatesProblemSetup, center.ProblemDetail),
            _ => formatter.GetString(StringKeys.UpdatesProblemBadRelease)
        };
    }

    [RelayCommand]
    private Task CheckAsync(CancellationToken cancellationToken)
    {
        return center.CheckAsync(false, cancellationToken);
    }

    [RelayCommand(IncludeCancelCommand = true)]
    private Task InstallAsync(CancellationToken cancellationToken)
    {
        return center.InstallAsync(cancellationToken);
    }

    /// <summary>
    /// The newer release's page, or the latest release when none is known.
    /// </summary>
    [RelayCommand]
    private void OpenReleasePage()
    {
        string page = center.Latest?.PageUrl ?? string.Empty;
        shell.OpenWebPage(page.Length > 0 ? page : SettingsViewModel.ReleasePageUrl);
    }
    #endregion

    #region Partial Methods
    partial void OnCheckAutomaticallyChanged(bool value)
    {
        if (isLoading)
            return;

        try
        {
            settingsStore.Save(settingsStore.Load() with { CheckForUpdatesAutomatically = value });
        }
        catch (Exception exception) when (exception is IOException || exception is UnauthorizedAccessException)
        {
            isLoading = true;
            CheckAutomatically = !value;
            isLoading = false;
        }
    }
    #endregion

    #region Event Handlers
    private void OnCenterChanged(object? sender, EventArgs e)
    {
        Show();
    }
    #endregion
}
