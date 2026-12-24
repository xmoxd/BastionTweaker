using System.Collections.ObjectModel;
using System.Globalization;
using Bastion.Core.Enums;
using Bastion.Core.Interfaces;
using Bastion.Core.Models;
using Bastion.Core.Services;
using Bastion.Presentation.Constants;
using Bastion.Presentation.Enums;
using Bastion.Presentation.Interfaces;
using Bastion.Presentation.Models;
using Bastion.Presentation.Services;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace Bastion.Presentation.ViewModels;

/// <summary>
/// The Gaming page's game session tab: the mode, how soon everything is put back, the games
/// Bastion recognises, what a session does, the session running now and the last one.
///
/// Every choice is saved at once through <see cref="GameSessionModeManager"/>, which keeps
/// the app and the sign-in task in step. A choice that cannot be saved is put back.
/// </summary>
public sealed partial class GamingViewModel : ObservableObject
{
    #region Constants
    private const int MaxBusyLines = 4;
    private const int MaxSummaryLines = 5;
    private const string XboxSource = "Xbox";
    #endregion

    #region Static Fields
    private static readonly int[] restoreSeconds = [30, 120, 300, 600];
    private static readonly string[] restoreKeys = [StringKeys.GamingRestore30Seconds, StringKeys.GamingRestore2Minutes, StringKeys.GamingRestore5Minutes, StringKeys.GamingRestore10Minutes];
    #endregion

    #region Fields
    private readonly GameSessionModeManager manager;
    private readonly IGameLibrary library;
    private readonly ICpuTopology topology;
    private readonly IActivityJournal activity;
    private readonly IDialogService dialogs;
    private readonly IFolderPicker picker;
    private readonly INavigationService navigation;
    private readonly DisplayFormatter formatter;
    private readonly TimeProvider timeProvider;
    private readonly SynchronizationContext? context;
    private GameSessionSettings settings;
    private bool isLoading;
    #endregion

    #region Bindable Properties
    /// <summary>
    /// 0 for the game session tab and 1 for the graphics tab.
    /// </summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsSessionView), nameof(IsGraphicsView))]
    public partial int ViewIndex { get; set; }

    /// <summary>
    /// 0 for Off, 1 for On and 2 for Automatic, as the selector shows them.
    /// </summary>
    [ObservableProperty]
    public partial int ModeIndex { get; set; }

    [ObservableProperty]
    public partial int RestoreIndex { get; set; }

    [ObservableProperty]
    public partial bool HoldBackPrograms { get; set; }

    [ObservableProperty]
    public partial bool UseEfficiencyCores { get; set; }

    [ObservableProperty]
    public partial bool PauseScans { get; set; }

    [ObservableProperty]
    public partial bool StopManualServices { get; set; }

    [ObservableProperty]
    public partial string HoldBackDetail { get; set; } = string.Empty;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasMessage))]
    public partial string MessageText { get; set; } = string.Empty;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsSessionIdle), nameof(ShowSummary))]
    public partial bool IsSessionActive { get; set; }

    [ObservableProperty]
    public partial string ActiveTitle { get; set; } = string.Empty;

    [ObservableProperty]
    public partial string ActiveDetail { get; set; } = string.Empty;

    [ObservableProperty]
    public partial string ActiveHeldBackText { get; set; } = string.Empty;

    [ObservableProperty]
    public partial string ActiveEfficiencyText { get; set; } = string.Empty;

    [ObservableProperty]
    public partial string ActiveScansText { get; set; } = string.Empty;

    [ObservableProperty]
    public partial string ActiveServicesText { get; set; } = string.Empty;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ShowSummary))]
    public partial bool HasSummary { get; set; }

    [ObservableProperty]
    public partial string SummaryTitle { get; set; } = string.Empty;

    [ObservableProperty]
    public partial string SummaryDetail { get; set; } = string.Empty;

    [ObservableProperty]
    public partial string SummaryHeldBackText { get; set; } = string.Empty;

    [ObservableProperty]
    public partial string SummaryEfficiencyText { get; set; } = string.Empty;

    [ObservableProperty]
    public partial string SummaryServicesText { get; set; } = string.Empty;

    [ObservableProperty]
    public partial string SummaryAppsText { get; set; } = string.Empty;
    #endregion

    #region Properties
    public IReadOnlyList<string> RestoreOptions { get; }

    public ObservableCollection<GameRowViewModel> Games { get; } = [];

    public ObservableCollection<ProgramRowViewModel> CloseApps { get; } = [];

    public ObservableCollection<SessionProgramLine> BusyNow { get; } = [];

    public ObservableCollection<SessionSummaryLine> SummaryLines { get; } = [];

    public bool IsSessionView
    {
        get
        {
            return ViewIndex == 0;
        }
    }

    public bool IsGraphicsView
    {
        get
        {
            return ViewIndex == 1;
        }
    }

    public bool HasCloseApps
    {
        get
        {
            return CloseApps.Count > 0;
        }
    }

    public bool HasMessage
    {
        get
        {
            return MessageText.Length > 0;
        }
    }

    public bool IsSessionIdle
    {
        get
        {
            return !IsSessionActive;
        }
    }

    public bool ShowSummary
    {
        get
        {
            return HasSummary && !IsSessionActive;
        }
    }

    public bool HasEfficiencyCores
    {
        get
        {
            return topology.EfficiencyCoreCount > 0 && topology.EfficiencyCpuSets.Count > 0;
        }
    }

    public string EfficiencyDetail
    {
        get
        {
            if (!HasEfficiencyCores)
                return formatter.Format(StringKeys.GamingEfficiencyNone, DisplayFormatter.FormatNumber(topology.PerformanceCoreCount));

            return formatter.Format(StringKeys.GamingEfficiencyDetail, DisplayFormatter.FormatNumber(topology.PerformanceCoreCount), DisplayFormatter.FormatNumber(topology.EfficiencyCoreCount));
        }
    }
    #endregion

    public GamingViewModel(GameSessionModeManager manager, IGameLibrary library, ICpuTopology topology, IActivityJournal activity, IDialogService dialogs, IFolderPicker picker, INavigationService navigation, ILocalizedStrings strings, TimeProvider timeProvider)
    {
        this.manager = manager;
        this.library = library;
        this.topology = topology;
        this.activity = activity;
        this.dialogs = dialogs;
        this.picker = picker;
        this.navigation = navigation;
        this.timeProvider = timeProvider;
        formatter = new DisplayFormatter(strings);
        context = SynchronizationContext.Current;
        RestoreOptions = restoreKeys.Select(formatter.GetString).ToList();
        CloseApps.CollectionChanged += (sender, e) => OnPropertyChanged(nameof(HasCloseApps));
        settings = manager.Read();
        Load(settings);
        manager.Host.Changed += OnHostChanged;
        ShowSession();
    }

    #region Public Methods
    /// <summary>
    /// Reads the session running now and the last one again.
    /// </summary>
    public void ShowSession()
    {
        ActiveSession? current = manager.Host.Engine.Current;
        IsSessionActive = current != null;

        if (current != null)
            ShowActive(current);
        else
            BusyNow.Clear();

        ShowLastSummary();
    }
    #endregion

    #region Private Methods
    private void Load(GameSessionSettings loaded)
    {
        isLoading = true;
        ModeIndex = (int)loaded.Mode;
        RestoreIndex = IndexOfRestore(loaded.RestoreAfterSeconds);
        HoldBackPrograms = loaded.HoldBackPrograms;
        UseEfficiencyCores = loaded.UseEfficiencyCores && HasEfficiencyCores;
        PauseScans = loaded.PauseScans;
        StopManualServices = loaded.StopManualServices;
        isLoading = false;
        HoldBackDetail = formatter.Format(StringKeys.GamingHoldBackDetail, formatter.FormatPlural(loaded.AlwaysHoldBack.Count, StringKeys.GamingProgramsOne, StringKeys.GamingPrograms, DisplayFormatter.FormatNumber(loaded.AlwaysHoldBack.Count)), DisplayFormatter.FormatNumber(loaded.NeverHoldBack.Count));
        ShowGames(loaded);
        CloseApps.Clear();

        foreach (string app in loaded.CloseApps)
            CloseApps.Add(new ProgramRowViewModel(app, RemoveCloseApp));
    }

    private void ShowGames(GameSessionSettings loaded)
    {
        Games.Clear();

        foreach (RecognizedGame game in library.GetGames(loaded.AddedGames).OrderBy(game => game.IsAddedByUser))
        {
            string source = game.IsAddedByUser ? formatter.GetString(StringKeys.GamingAddedByYou) : DescribeSource(game.Source);
            Games.Add(new GameRowViewModel(game.Name, formatter.Format(StringKeys.GamingGameDetail, source, game.Path), game.Path, game.IsAddedByUser, RemoveGame));
        }
    }

    /// <summary>
    /// Saves the settings with one change. When it cannot be saved, the page shows the saved
    /// choices again and says why.
    /// </summary>
    private bool Save(GameSessionSettings changed)
    {
        MessageText = string.Empty;
        AutoScanSaveResult result = manager.Save(changed);

        if (result == AutoScanSaveResult.Saved)
        {
            settings = changed;
            Load(settings);
            return true;
        }

        MessageText = formatter.GetString(result switch
        {
            AutoScanSaveResult.NeedsInstall => StringKeys.GamingNeedsInstall,
            AutoScanSaveResult.AgentNotVerified => StringKeys.GamingAgentNotVerified,
            _ => StringKeys.GamingSaveFailed
        });
        PutBack();
        return false;
    }

    /// <summary>
    /// A selector ignores a value that changes back during its own update, so the saved
    /// choices are shown again after it; with no synchronization context, at once.
    /// </summary>
    private void PutBack()
    {
        if (context == null)
        {
            Load(settings);
            return;
        }

        context.Post(_ => Load(settings), null);
    }

    [RelayCommand]
    private async Task AddGameAsync()
    {
        string? path = await picker.PickProgramAsync();

        if (path == null || settings.AddedGames.Contains(path, StringComparer.OrdinalIgnoreCase))
            return;

        Save(settings with { AddedGames = [.. settings.AddedGames, path] });
    }

    private void RemoveGame(GameRowViewModel row)
    {
        Save(settings with { AddedGames = settings.AddedGames.Where(game => !string.Equals(game, row.Path, StringComparison.OrdinalIgnoreCase)).ToList() });
    }

    [RelayCommand]
    private async Task ChooseProgramsAsync()
    {
        ProgramListsViewModel lists = new ProgramListsViewModel(settings.AlwaysHoldBack, settings.NeverHoldBack, picker);

        if (!await dialogs.ShowProgramListsAsync(lists))
            return;

        Save(settings with { AlwaysHoldBack = lists.AlwaysEntries(), NeverHoldBack = lists.NeverEntries() });
    }

    /// <summary>
    /// An app is added to the close list only after the person agrees. It is kept by file
    /// name, and asked to close the way its window's close button would.
    /// </summary>
    [RelayCommand]
    private async Task AddCloseAppAsync()
    {
        string? path = await picker.PickProgramAsync();

        if (path == null)
            return;

        string fileName = Path.GetFileName(path);

        if (settings.CloseApps.Contains(fileName, StringComparer.OrdinalIgnoreCase))
            return;

        string name = ProgramRowViewModel.NameOf(fileName);
        string message = formatter.Format(StringKeys.GamingCloseAppMessage, name) + Environment.NewLine + Environment.NewLine + formatter.GetString(StringKeys.GamingCloseAppNote);

        if (!await dialogs.ConfirmAsync(formatter.Format(StringKeys.GamingCloseAppTitle, name), message, formatter.GetString(StringKeys.GamingCloseAppConfirm), formatter.GetString(StringKeys.GamingCancel)))
            return;

        Save(settings with { CloseApps = [.. settings.CloseApps, fileName] });
    }

    private void RemoveCloseApp(ProgramRowViewModel row)
    {
        Save(settings with { CloseApps = settings.CloseApps.Where(app => !string.Equals(app, row.Entry, StringComparison.OrdinalIgnoreCase)).ToList() });
    }

    [RelayCommand]
    private void EndSession()
    {
        manager.Host.Engine.Stop();
        ShowSession();
    }

    [RelayCommand]
    private void OpenHistory()
    {
        navigation.NavigateTo(AppPage.History, null);
    }

    private void ShowActive(ActiveSession current)
    {
        DateTimeOffset now = timeProvider.GetUtcNow();
        List<SessionChange> programChanges = current.Changes.Where(change => change.Kind != SessionChangeKind.Service).ToList();
        int heldBack = programChanges.Select(change => (change.ProcessId, change.StartTime)).Distinct().Count();
        int onEfficiencyCores = programChanges.Where(change => change.Kind == SessionChangeKind.EfficiencyCores).Select(change => (change.ProcessId, change.StartTime)).Distinct().Count();
        int services = current.Changes.Count(change => change.Kind == SessionChangeKind.Service);
        ActiveTitle = formatter.Format(StringKeys.GamingActiveTitle, current.GameName);
        ActiveDetail = formatter.Format(StringKeys.GamingActiveDetail, DisplayFormatter.FormatTime(current.StartedAt), FormatLength(now - current.StartedAt), RestoreOptions[Math.Clamp(RestoreIndex, 0, RestoreOptions.Count - 1)]);
        ActiveHeldBackText = formatter.FormatPlural(heldBack, StringKeys.GamingProgramsOne, StringKeys.GamingPrograms, DisplayFormatter.FormatNumber(heldBack));
        ActiveEfficiencyText = formatter.FormatPlural(onEfficiencyCores, StringKeys.GamingProgramsOne, StringKeys.GamingPrograms, DisplayFormatter.FormatNumber(onEfficiencyCores));
        ActiveScansText = formatter.GetString(current.ScansPaused ? StringKeys.GamingScansPaused : settings.PauseScans ? StringKeys.GamingScansRunning : StringKeys.GamingScansTurnedOff);

        if (services > 0)
            ActiveServicesText = formatter.FormatPlural(services, StringKeys.GamingServicesOne, StringKeys.GamingServices, DisplayFormatter.FormatNumber(services));
        else
            ActiveServicesText = formatter.GetString(settings.StopManualServices ? StringKeys.GamingNone : StringKeys.GamingNoneTurnedOff);

        BusyNow.Clear();

        foreach (ProgramUsage usage in current.Busiest.Where(usage => usage.WasHeldBack).Take(MaxBusyLines))
            BusyNow.Add(new SessionProgramLine(ProgramRowViewModel.NameOf(usage.Name), DescribeChanges(usage.Changes)));
    }

    private void ShowLastSummary()
    {
        GameSessionSummary? last = activity.ReadAll()
            .Where(record => record.Kind == ActivityKind.GameSession && record.Session != null)
            .OrderByDescending(record => record.At)
            .Select(record => record.Session)
            .FirstOrDefault();
        HasSummary = last != null;
        SummaryLines.Clear();

        if (last == null)
            return;

        SummaryTitle = formatter.Format(StringKeys.GamingSummaryTitle, last.GameName);
        SummaryDetail = formatter.Format(StringKeys.GamingSummaryDetail, DescribeDay(last.StartedAt), DisplayFormatter.FormatTime(last.StartedAt), DisplayFormatter.FormatTime(last.EndedAt), FormatLength(last.EndedAt - last.StartedAt), DisplayFormatter.FormatTime(last.RestoredAt == default ? last.EndedAt : last.RestoredAt));
        SummaryHeldBackText = formatter.FormatPlural(last.HeldBack.Count, StringKeys.GamingProgramsOne, StringKeys.GamingPrograms, DisplayFormatter.FormatNumber(last.HeldBack.Count));
        SummaryEfficiencyText = formatter.FormatPlural(last.OnEfficiencyCores, StringKeys.GamingProgramsOne, StringKeys.GamingPrograms, DisplayFormatter.FormatNumber(last.OnEfficiencyCores));
        SummaryServicesText = last.StoppedServices.Count == 0 ? formatter.GetString(StringKeys.GamingNone) : formatter.FormatPlural(last.StoppedServices.Count, StringKeys.GamingServicesOne, StringKeys.GamingServices, DisplayFormatter.FormatNumber(last.StoppedServices.Count));
        SummaryAppsText = last.ClosedApps.Count == 0 ? formatter.GetString(StringKeys.GamingNone) : string.Join(formatter.GetString(StringKeys.CleanListSeparator), last.ClosedApps.Select(ProgramRowViewModel.NameOf));

        foreach (ProgramUsage usage in last.Busiest.Take(MaxSummaryLines))
        {
            string share = (usage.ProcessorShare * 100).ToString("0.0", CultureInfo.CurrentCulture);
            SummaryLines.Add(new SessionSummaryLine(ProgramRowViewModel.NameOf(usage.Name), formatter.Format(StringKeys.GamingPercent, share), formatter.FormatTotalSize(usage.DiskBytes), usage.Suggestion ?? formatter.GetString(StringKeys.GamingNoSuggestion)));
        }
    }

    private string DescribeChanges(IReadOnlyList<SessionChangeKind> changes)
    {
        List<string> parts = [];

        if (changes.Contains(SessionChangeKind.Priority))
            parts.Add(formatter.GetString(StringKeys.GamingChangePriority));

        if (changes.Contains(SessionChangeKind.EfficiencyMode))
            parts.Add(formatter.GetString(StringKeys.GamingChangeEfficiencyMode));

        if (changes.Contains(SessionChangeKind.EfficiencyCores))
            parts.Add(formatter.GetString(StringKeys.GamingChangeEfficiencyCores));

        string joined = string.Join(formatter.GetString(StringKeys.CleanListSeparator), parts);
        return joined.Length > 0 ? char.ToUpper(joined[0], CultureInfo.CurrentCulture) + joined[1..] : joined;
    }

    private string DescribeSource(string source)
    {
        if (string.Equals(source, XboxSource, StringComparison.OrdinalIgnoreCase))
            return formatter.GetString(StringKeys.GamingSourceXbox);

        return source;
    }

    private string DescribeDay(DateTimeOffset at)
    {
        DateTime day = at.ToLocalTime().Date;
        DateTime today = timeProvider.GetLocalNow().Date;

        if (day == today)
            return formatter.GetString(StringKeys.GamingToday);

        if (day == today.AddDays(-1))
            return formatter.GetString(StringKeys.GamingYesterday);

        return formatter.FormatShortDate(at);
    }

    /// <summary>
    /// "34 minutes", "1 hour 52 minutes", "2 hours".
    /// </summary>
    private string FormatLength(TimeSpan length)
    {
        int minutes = Math.Max(0, (int)length.TotalMinutes);

        if (minutes < 1)
            return formatter.GetString(StringKeys.GamingUnderMinute);

        int hours = minutes / 60;
        string minuteText = formatter.FormatPlural(minutes % 60, StringKeys.GamingMinutesOne, StringKeys.GamingMinutes, DisplayFormatter.FormatNumber(minutes % 60));

        if (hours == 0)
            return minuteText;

        string hourText = formatter.FormatPlural(hours, StringKeys.GamingHoursOne, StringKeys.GamingHours, DisplayFormatter.FormatNumber(hours));
        return minutes % 60 == 0 ? hourText : formatter.Format(StringKeys.GamingHoursMinutes, hourText, minuteText);
    }
    #endregion

    #region Partial Methods
    partial void OnModeIndexChanged(int value)
    {
        if (isLoading || value < 0 || value > (int)GameSessionMode.Automatic || value == (int)settings.Mode)
            return;

        Save(settings with { Mode = (GameSessionMode)value });
        ShowSession();
    }

    partial void OnRestoreIndexChanged(int value)
    {
        if (isLoading || value < 0 || value >= restoreSeconds.Length)
            return;

        Save(settings with { RestoreAfterSeconds = restoreSeconds[value] });
    }

    partial void OnHoldBackProgramsChanged(bool value)
    {
        if (!isLoading)
            Save(settings with { HoldBackPrograms = value });
    }

    partial void OnUseEfficiencyCoresChanged(bool value)
    {
        if (!isLoading)
            Save(settings with { UseEfficiencyCores = value });
    }

    partial void OnPauseScansChanged(bool value)
    {
        if (!isLoading)
            Save(settings with { PauseScans = value });
    }

    partial void OnStopManualServicesChanged(bool value)
    {
        if (!isLoading)
            Save(settings with { StopManualServices = value });
    }
    #endregion

    #region Event Handlers
    /// <summary>
    /// The host reports from a background thread; the page is updated on its own.
    /// </summary>
    private void OnHostChanged(object? sender, EventArgs e)
    {
        if (context == null)
        {
            ShowSession();
            return;
        }

        context.Post(_ => ShowSession(), null);
    }
    #endregion

    #region Static Methods
    private static int IndexOfRestore(int seconds)
    {
        int index = Array.IndexOf(restoreSeconds, seconds);
        return index >= 0 ? index : Array.IndexOf(restoreSeconds, GameSessionSettings.DefaultRestoreAfterSeconds);
    }
    #endregion
}
