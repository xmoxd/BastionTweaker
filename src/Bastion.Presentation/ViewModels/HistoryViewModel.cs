using System.Collections.ObjectModel;
using System.Globalization;
using Bastion.Core.Enums;
using Bastion.Core.Models;
using Bastion.Core.Services;
using Bastion.Presentation.Constants;
using Bastion.Presentation.Interfaces;
using Bastion.Presentation.Services;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace Bastion.Presentation.ViewModels;

/// <summary>
/// History: every clean, startup change, service change and uninstall, newest first,
/// split into Today and Earlier. Startup and service changes can be undone; cleans and
/// uninstalls can't. An undo goes through the same manager as the change, so it is
/// journaled too and the change then shows as Undone.
/// </summary>
public sealed partial class HistoryViewModel : ObservableObject
{
    #region Constants
    private const string CleanGlyph = "\uEA99";
    private const string StartupGlyph = "\uE945";
    private const string ServiceGlyph = "\uE9F5";
    private const string AppGlyph = "\uE71D";
    private const string TweakGlyph = "\uE9E9";
    private const string UnlockGlyph = "\uE785";
    private const string VaultGlyph = "\uE72E";
    private const string SubscriptionGlyph = "\uE8C7";
    private const string GameGlyph = "\uE7FC";
    private const string LargeFilesGlyph = "\uE8B7";
    #endregion

    #region Static Fields
    private static readonly Dictionary<StartupLocation, string> sourceKeys = new Dictionary<StartupLocation, string>
    {
        [StartupLocation.RegistryCurrentUser] = StringKeys.StartupSourceRegistryCurrentUser,
        [StartupLocation.RegistryAllUsers] = StringKeys.StartupSourceRegistryAllUsers,
        [StartupLocation.RegistryAllUsers32] = StringKeys.StartupSourceRegistryAllUsers32,
        [StartupLocation.StartupFolderCurrentUser] = StringKeys.StartupSourceFolderCurrentUser,
        [StartupLocation.StartupFolderAllUsers] = StringKeys.StartupSourceFolderAllUsers,
        [StartupLocation.ScheduledTask] = StringKeys.StartupSourceScheduledTask,
        [StartupLocation.BackgroundTask] = StringKeys.StartupSourceBackgroundTask
    };

    private static readonly Dictionary<PersonalAction, string> personalKeys = new Dictionary<PersonalAction, string>
    {
        [PersonalAction.Created] = StringKeys.HistoryPersonalCreated,
        [PersonalAction.Changed] = StringKeys.HistoryPersonalChanged,
        [PersonalAction.Deleted] = StringKeys.HistoryPersonalDeleted,
        [PersonalAction.Copied] = StringKeys.HistoryPersonalCopied,
        [PersonalAction.Exported] = StringKeys.HistoryPersonalExported,
        [PersonalAction.Imported] = StringKeys.HistoryPersonalImported,
        [PersonalAction.Moved] = StringKeys.HistoryPersonalMoved,
        [PersonalAction.Restored] = StringKeys.HistoryPersonalRestored,
        [PersonalAction.BackedUp] = StringKeys.HistoryPersonalBackedUp,
        [PersonalAction.PasswordChanged] = StringKeys.HistoryPersonalPasswordChanged,
        [PersonalAction.MarkedPaid] = StringKeys.HistoryPersonalMarkedPaid,
        [PersonalAction.Skipped] = StringKeys.HistoryPersonalSkipped,
        [PersonalAction.Cancelled] = StringKeys.HistoryPersonalCancelled
    };

    private static readonly Dictionary<ServiceStartType, string> startTypeKeys = new Dictionary<ServiceStartType, string>
    {
        [ServiceStartType.Automatic] = StringKeys.ServicesStartTypeAutomatic,
        [ServiceStartType.Manual] = StringKeys.ServicesStartTypeManual,
        [ServiceStartType.Disabled] = StringKeys.ServicesStartTypeOff
    };
    #endregion

    #region Fields
    private readonly HistoryReader reader;
    private readonly StartupManager startup;
    private readonly ServiceManager services;
    private readonly TweakManager tweaks;
    private readonly TimeProvider timeProvider;
    private readonly DisplayFormatter formatter;
    private readonly List<HistoryRowViewModel> allRows = [];
    private IReadOnlyDictionary<string, string> tweakNameKeys = new Dictionary<string, string>();
    #endregion

    #region Bindable Properties
    [ObservableProperty]
    public partial string SearchText { get; set; } = string.Empty;

    [ObservableProperty]
    public partial string CountText { get; set; } = string.Empty;

    [ObservableProperty]
    public partial bool IsLoading { get; set; }

    [ObservableProperty]
    public partial bool HasToday { get; set; }

    [ObservableProperty]
    public partial bool HasEarlier { get; set; }

    [ObservableProperty]
    public partial bool IsEmpty { get; set; }

    [ObservableProperty]
    public partial string EmptyText { get; set; } = string.Empty;

    [ObservableProperty]
    public partial string MessageTitle { get; set; } = string.Empty;

    [ObservableProperty]
    public partial string MessageText { get; set; } = string.Empty;

    [ObservableProperty]
    public partial bool IsMessageOpen { get; set; }
    #endregion

    #region Properties
    public ObservableCollection<HistoryRowViewModel> Today { get; } = [];

    public ObservableCollection<HistoryRowViewModel> Earlier { get; } = [];
    #endregion

    public HistoryViewModel(HistoryReader reader, StartupManager startup, ServiceManager services, TweakManager tweaks, ILocalizedStrings strings, TimeProvider timeProvider)
    {
        this.reader = reader;
        this.startup = startup;
        this.services = services;
        this.tweaks = tweaks;
        this.timeProvider = timeProvider;
        formatter = new DisplayFormatter(strings);
    }

    #region Public Methods
    /// <summary>
    /// Reads every journal again, off the UI thread.
    /// </summary>
    public async Task LoadAsync()
    {
        IsLoading = true;
        IReadOnlyList<HistoryEntry> entries = await Task.Run(reader.ReadAll);
        tweakNameKeys = await tweaks.ReadNameKeysAsync(CancellationToken.None);
        allRows.Clear();

        foreach (HistoryEntry entry in entries)
            allRows.Add(CreateRow(entry));

        CountText = formatter.Format(StringKeys.HistoryCount, formatter.FormatCount(allRows.Count, StringKeys.HistoryChangeCountOne, StringKeys.HistoryChangeCountOther));
        ApplyFilter();
        IsLoading = false;
    }
    #endregion

    #region Private Methods
    private HistoryRowViewModel CreateRow(HistoryEntry entry)
    {
        (string glyph, string title, string detail) = entry.Category switch
        {
            HistoryCategory.Clean => (CleanGlyph, formatter.Format(StringKeys.HistoryCleaned, formatter.FormatCompactSize(entry.Clean!.BytesFreed)), CleanDetail(entry.Clean)),
            HistoryCategory.Startup => (StartupGlyph, StartupTitle(entry.Startup!), formatter.Format(StringKeys.HistoryStartupDetail, formatter.GetString(sourceKeys[entry.Startup!.Location]))),
            HistoryCategory.Service => (ServiceGlyph, ServiceTitle(entry.Service!), ServiceDetail(entry.Service!)),
            HistoryCategory.Tweak => (TweakGlyph, formatter.Format(entry.Tweak!.TurnedOn ? StringKeys.HistoryTweakOn : StringKeys.HistoryTweakOff, TweakName(entry.Tweak.TweakId)), formatter.GetString(StringKeys.HistoryTweakDetail)),
            HistoryCategory.Unlock => (UnlockGlyph, UnlockTitle(entry.Unlock!), UnlockDetail(entry.Unlock!)),
            HistoryCategory.Vault => (VaultGlyph, formatter.Format(personalKeys[entry.Personal!.Action], entry.Personal.Subject), formatter.GetString(StringKeys.HistoryVaultDetail)),
            HistoryCategory.Subscription => (SubscriptionGlyph, formatter.Format(personalKeys[entry.Personal!.Action], entry.Personal.Subject), formatter.GetString(StringKeys.HistorySubscriptionDetail)),
            HistoryCategory.GameSession => (GameGlyph, ActivityTitle(entry.Activity!), ActivityDetail(entry.Activity!)),
            HistoryCategory.LargeFiles => (LargeFilesGlyph, ActivityTitle(entry.Activity!), ActivityDetail(entry.Activity!)),
            _ => (AppGlyph, AppTitle(entry.App!), AppDetail(entry.App!))
        };
        string state = entry.State switch
        {
            HistoryState.Undone => formatter.GetString(StringKeys.HistoryUndone),
            HistoryState.ChangedLater => formatter.GetString(StringKeys.HistoryChangedLater),
            HistoryState.CantBeUndone => formatter.GetString(StringKeys.HistoryCantBeUndone),
            HistoryState.InRecycleBin => formatter.GetString(StringKeys.HistoryInRecycleBin),
            HistoryState.Restored => formatter.GetString(StringKeys.HistoryRestored),
            _ => string.Empty
        };
        return new HistoryRowViewModel(entry, glyph, title, detail, TimeOf(entry.At), entry.State == HistoryState.CanUndo, state, UndoAsync);
    }

    private string ActivityTitle(ActivityRecord record)
    {
        return record.Kind switch
        {
            ActivityKind.GameSession => formatter.Format(StringKeys.HistoryGameSession, record.Session?.GameName ?? string.Empty),
            ActivityKind.SessionRepaired => formatter.GetString(StringKeys.HistorySessionRepaired),
            ActivityKind.FileMoved => formatter.Format(StringKeys.HistoryFileMoved, ItemName(record.Path ?? string.Empty), Path.GetPathRoot(record.Destination ?? string.Empty) ?? string.Empty),
            _ => formatter.Format(StringKeys.HistoryUnlockRecycled, ItemName(record.Path ?? string.Empty))
        };
    }

    private string ActivityDetail(ActivityRecord record)
    {
        switch (record.Kind)
        {
            case ActivityKind.GameSession:
                GameSessionSummary? session = record.Session;
                if (session == null)
                    return string.Empty;
                string programs = formatter.FormatCount(session.HeldBack.Count, StringKeys.HistoryProgramCountOne, StringKeys.HistoryProgramCountOther);
                return formatter.Format(StringKeys.HistoryGameSessionDetail, formatter.FormatDuration(session.EndedAt - session.StartedAt), programs);
            case ActivityKind.SessionRepaired:
                string changes = formatter.FormatCount(record.Restored, StringKeys.HistoryChangeCountOne, StringKeys.HistoryChangeCountOther);
                return formatter.Format(StringKeys.HistorySessionRepairedDetail, changes, record.Session?.GameName ?? ItemName(record.Path ?? string.Empty));
            case ActivityKind.FileMoved:
                return formatter.Format(StringKeys.HistoryFileMovedDetail, record.Path ?? string.Empty);
            default:
                return formatter.Format(StringKeys.HistoryLargeFileRecycledDetail, record.Path ?? string.Empty);
        }
    }

    private string CleanDetail(CleanRunSummary clean)
    {
        if (clean.DeletedFileCount == 1)
            return formatter.GetString(StringKeys.HistoryCleanFilesOne);

        return formatter.Format(StringKeys.HistoryCleanFilesOther, clean.DeletedFileCount.ToString("N0", CultureInfo.CurrentCulture));
    }

    private string StartupTitle(StartupChange change)
    {
        if (change.Location == StartupLocation.BackgroundTask)
            return formatter.Format(change.IsEnabled ? StringKeys.HistoryTaskOn : StringKeys.HistoryTaskOff, change.EntryName);

        return formatter.Format(change.IsEnabled ? StringKeys.HistoryStartupOn : StringKeys.HistoryStartupOff, change.EntryName);
    }

    private string ServiceTitle(ServiceChange change)
    {
        return change.Kind switch
        {
            ServiceChangeKind.StartType => formatter.Format(StringKeys.HistoryServiceStartType, change.DisplayName, formatter.GetString(startTypeKeys[change.StartType])),
            ServiceChangeKind.Start => formatter.Format(StringKeys.HistoryServiceStarted, change.DisplayName),
            _ => formatter.Format(StringKeys.HistoryServiceStopped, change.DisplayName)
        };
    }

    private string AppTitle(AppChange change)
    {
        if (change.Kind != AppKind.BuiltIn)
            return formatter.Format(StringKeys.HistoryAppUninstalled, change.Name);

        return formatter.Format(change.IsRestore ? StringKeys.HistoryAppRestored : StringKeys.HistoryAppRemovedForEveryone, change.Name);
    }

    private string AppDetail(AppChange change)
    {
        string key = change.Kind switch
        {
            AppKind.Store => StringKeys.HistoryAppStoreDetail,
            AppKind.BuiltIn => change.IsRestore ? StringKeys.HistoryAppBuiltInRestoredDetail : StringKeys.HistoryAppBuiltInDetail,
            _ => StringKeys.HistoryAppDesktopDetail
        };
        return formatter.GetString(key);
    }

    private string ServiceDetail(ServiceChange change)
    {
        if (change.Kind == ServiceChangeKind.StartType)
            return formatter.Format(StringKeys.HistoryServiceWas, formatter.GetString(startTypeKeys[change.WasStartType]));

        return formatter.GetString(StringKeys.HistoryServiceStartTypeUnchanged);
    }

    private string TweakName(string tweakId)
    {
        if (tweakNameKeys.TryGetValue(tweakId, out string? nameKey))
            return formatter.GetString(nameKey);

        return formatter.GetString(StringKeys.HistoryTweakRemoved);
    }

    private string UnlockTitle(UnlockChange change)
    {
        string key = change.Kind switch
        {
            UnlockChangeKind.ClosedApp => StringKeys.HistoryUnlockClosedApp,
            UnlockChangeKind.EndedProcess => StringKeys.HistoryUnlockEndedProcess,
            UnlockChangeKind.StoppedService => StringKeys.HistoryUnlockStoppedService,
            UnlockChangeKind.Deleted => StringKeys.HistoryUnlockDeleted,
            UnlockChangeKind.DeleteScheduled => StringKeys.HistoryUnlockDeleteScheduled,
            UnlockChangeKind.MovedToRecycleBin => StringKeys.HistoryUnlockRecycled,
            _ => StringKeys.HistoryUnlockDeletedAtSignIn
        };
        return formatter.Format(key, IsDeletion(change.Kind) ? ItemName(change.Subject) : change.Subject);
    }

    private string UnlockDetail(UnlockChange change)
    {
        string? path = IsDeletion(change.Kind) ? change.Subject : change.Detail;

        if (string.IsNullOrWhiteSpace(path))
            return formatter.GetString(StringKeys.HistoryUnlockDetailNoPath);

        return formatter.Format(StringKeys.HistoryUnlockDetail, path);
    }

    private string TimeOf(DateTimeOffset at)
    {
        DateTimeOffset local = at.ToLocalTime();
        bool isToday = local.Date == timeProvider.GetLocalNow().Date;
        return local.ToString(formatter.GetString(isToday ? StringKeys.HistoryTimeToday : StringKeys.HistoryTimeEarlier), CultureInfo.CurrentCulture);
    }

    private async Task UndoAsync(HistoryRowViewModel row)
    {
        row.IsBusy = true;
        CloseMessage();
        string? failure = row.Entry.Category switch
        {
            HistoryCategory.Startup => await UndoStartupAsync(row.Entry.Id),
            HistoryCategory.Tweak => await UndoTweakAsync(row.Entry.Id, TweakName(row.Entry.Tweak!.TweakId)),
            _ => await UndoServiceAsync(row.Entry.Id)
        };
        row.IsBusy = false;

        if (failure != null)
        {
            ShowMessage(formatter.Format(StringKeys.HistoryUndoFailedTitle, row.Title), failure);
            return;
        }

        await LoadAsync();
    }

    private async Task<string?> UndoStartupAsync(string changeId)
    {
        StartupChangeResult result = await startup.UndoAsync(changeId, CancellationToken.None);
        return result switch
        {
            StartupChangeResult.Changed => null,
            StartupChangeResult.Declined => formatter.GetString(StringKeys.HistoryUndoDeclined),
            StartupChangeResult.NeedsAdministrator => formatter.GetString(StringKeys.HistoryUndoNeedsAdministrator),
            StartupChangeResult.Unchanged => formatter.GetString(StringKeys.HistoryUndoAlreadyThatWay),
            _ => formatter.GetString(StringKeys.HistoryUndoFailed)
        };
    }

    private async Task<string?> UndoServiceAsync(string changeId)
    {
        ServiceChangeOutcome outcome = await services.UndoAsync(changeId, CancellationToken.None);
        return outcome.Result switch
        {
            ServiceChangeResult.Changed => null,
            ServiceChangeResult.Unchanged => formatter.GetString(StringKeys.HistoryUndoAlreadyThatWay),
            ServiceChangeResult.NotFound => formatter.GetString(StringKeys.HistoryUndoNotFound),
            ServiceChangeResult.NeededByRunningService => formatter.Format(StringKeys.HistoryUndoNeededBy, outcome.Detail ?? string.Empty),
            ServiceChangeResult.TurnedOff => formatter.GetString(StringKeys.HistoryUndoTurnedOff),
            _ => string.IsNullOrWhiteSpace(outcome.Detail) ? formatter.GetString(StringKeys.HistoryUndoFailed) : outcome.Detail
        };
    }

    private async Task<string?> UndoTweakAsync(string changeId, string name)
    {
        TweakChangeResult result = await tweaks.UndoAsync(changeId, CancellationToken.None);
        return result switch
        {
            TweakChangeResult.Changed => null,
            TweakChangeResult.Unchanged => formatter.GetString(StringKeys.HistoryUndoAlreadyThatWay),
            TweakChangeResult.NoDesktopUser => formatter.Format(StringKeys.TweaksNoDesktopUser, name),
            TweakChangeResult.NotOffered => formatter.Format(StringKeys.TweaksNotOffered, name),
            _ => formatter.GetString(StringKeys.HistoryUndoFailed)
        };
    }

    [RelayCommand]
    private void CloseMessage()
    {
        IsMessageOpen = false;
        MessageTitle = string.Empty;
        MessageText = string.Empty;
    }

    private void ShowMessage(string title, string message)
    {
        MessageTitle = title;
        MessageText = message;
        IsMessageOpen = true;
    }

    private void ApplyFilter()
    {
        string search = SearchText.Trim();
        DateTime today = timeProvider.GetLocalNow().Date;
        Today.Clear();
        Earlier.Clear();

        foreach (HistoryRowViewModel row in allRows.Where(row => Matches(row, search)))
        {
            if (row.Entry.At.ToLocalTime().Date == today)
                Today.Add(row);
            else
                Earlier.Add(row);
        }

        HasToday = Today.Count > 0;
        HasEarlier = Earlier.Count > 0;
        IsEmpty = !HasToday && !HasEarlier;
        EmptyText = formatter.GetString(allRows.Count == 0 ? StringKeys.HistoryEmpty : StringKeys.HistoryNoMatches);
    }
    #endregion

    #region Partial Methods
    partial void OnSearchTextChanged(string value)
    {
        ApplyFilter();
    }
    #endregion

    #region Static Methods
    private static bool IsDeletion(UnlockChangeKind kind)
    {
        return kind is UnlockChangeKind.Deleted or UnlockChangeKind.DeleteScheduled or UnlockChangeKind.DeletedAtSignIn or UnlockChangeKind.MovedToRecycleBin;
    }

    private static string ItemName(string path)
    {
        string name = Path.GetFileName(Path.TrimEndingDirectorySeparator(path));
        return name.Length == 0 ? path : name;
    }

    private static bool Matches(HistoryRowViewModel row, string search)
    {
        if (search.Length == 0)
            return true;

        return row.Title.Contains(search, StringComparison.CurrentCultureIgnoreCase)
            || row.DetailText.Contains(search, StringComparison.CurrentCultureIgnoreCase);
    }
    #endregion
}
