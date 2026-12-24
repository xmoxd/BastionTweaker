using System.Collections.ObjectModel;
using Bastion.Core.Enums;
using Bastion.Core.Models;
using Bastion.Core.Services;
using Bastion.Presentation.Constants;
using Bastion.Presentation.Interfaces;
using Bastion.Presentation.Services;
using CommunityToolkit.Mvvm.ComponentModel;

namespace Bastion.Presentation.ViewModels;

/// <summary>
/// The Startup page: every Run key entry, Startup folder item and sign-in task, with a
/// toggle each and a search box.
///
/// Turning an entry off or on goes through <see cref="StartupManager"/>, which uses Task
/// Manager's mechanism, journals the change and hands entries that need administrator
/// rights to the elevated agent. When the change does not happen, the toggle goes back
/// and a message says why.
/// </summary>
public sealed partial class StartupViewModel : ObservableObject
{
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

    private static readonly Dictionary<TaskSchedule, string> scheduleKeys = new Dictionary<TaskSchedule, string>
    {
        [TaskSchedule.Startup] = StringKeys.StartupScheduleStartup,
        [TaskSchedule.Daily] = StringKeys.StartupScheduleDaily,
        [TaskSchedule.Weekly] = StringKeys.StartupScheduleWeekly,
        [TaskSchedule.Monthly] = StringKeys.StartupScheduleMonthly,
        [TaskSchedule.Once] = StringKeys.StartupScheduleOnce,
        [TaskSchedule.Idle] = StringKeys.StartupScheduleIdle,
        [TaskSchedule.Event] = StringKeys.StartupScheduleEvent
    };
    #endregion

    #region Fields
    private readonly StartupManager manager;
    private readonly DisplayFormatter formatter;
    private readonly List<StartupEntryViewModel> allEntries = [];
    private readonly Dictionary<StartupGroup, string> emptyTexts;
    #endregion

    #region Bindable Properties
    [ObservableProperty]
    public partial string SearchText { get; set; } = string.Empty;

    [ObservableProperty]
    public partial string CountText { get; set; } = string.Empty;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasMessage))]
    public partial string MessageText { get; set; } = string.Empty;

    [ObservableProperty]
    public partial bool IsLoading { get; set; }
    #endregion

    #region Properties
    public ObservableCollection<StartupGroupViewModel> Groups { get; } = [];

    public bool HasMessage
    {
        get
        {
            return MessageText.Length > 0;
        }
    }
    #endregion

    public StartupViewModel(StartupManager manager, ILocalizedStrings strings)
    {
        this.manager = manager;
        formatter = new DisplayFormatter(strings);
        emptyTexts = new Dictionary<StartupGroup, string>
        {
            [StartupGroup.Registry] = formatter.GetString(StringKeys.StartupGroupRegistryEmpty),
            [StartupGroup.StartupFolder] = formatter.GetString(StringKeys.StartupGroupFolderEmpty),
            [StartupGroup.ScheduledTask] = formatter.GetString(StringKeys.StartupGroupTasksEmpty),
            [StartupGroup.BackgroundTask] = formatter.GetString(StringKeys.StartupGroupBackgroundEmpty)
        };
        Groups.Add(new StartupGroupViewModel(StartupGroup.Registry, formatter.GetString(StringKeys.StartupGroupRegistry), formatter.GetString(StringKeys.StartupGroupRegistryDetail), emptyTexts[StartupGroup.Registry]));
        Groups.Add(new StartupGroupViewModel(StartupGroup.StartupFolder, formatter.GetString(StringKeys.StartupGroupFolder), formatter.GetString(StringKeys.StartupGroupFolderDetail), emptyTexts[StartupGroup.StartupFolder]));
        Groups.Add(new StartupGroupViewModel(StartupGroup.ScheduledTask, formatter.GetString(StringKeys.StartupGroupTasks), formatter.GetString(StringKeys.StartupGroupTasksDetail), emptyTexts[StartupGroup.ScheduledTask]));
        Groups.Add(new StartupGroupViewModel(StartupGroup.BackgroundTask, formatter.GetString(StringKeys.StartupGroupBackground), formatter.GetString(StringKeys.StartupGroupBackgroundDetail), emptyTexts[StartupGroup.BackgroundTask]));
    }

    #region Public Methods
    /// <summary>
    /// Reads every entry again, off the UI thread: reading tasks and file versions is slow.
    /// </summary>
    public async Task LoadAsync()
    {
        IsLoading = true;
        IReadOnlyList<StartupEntry> entries;

        try
        {
            entries = await Task.Run(manager.ReadAll);
        }
        catch (Exception exception) when (exception is IOException || exception is UnauthorizedAccessException || exception is InvalidOperationException)
        {
            MessageText = exception.Message;
            IsLoading = false;
            return;
        }

        string unknownPublisher = formatter.GetString(StringKeys.StartupUnknownPublisher);

        allEntries.Clear();

        foreach (StartupEntry entry in entries)
        {
            string publisher = string.IsNullOrWhiteSpace(entry.Publisher) ? unknownPublisher : entry.Publisher;
            allEntries.Add(new StartupEntryViewModel(entry, publisher, SourceOf(entry), ChangeEnabledAsync));
        }

        ApplyFilter();
        UpdateCount();
        IsLoading = false;
    }
    #endregion

    #region Private Methods
    private async Task ChangeEnabledAsync(StartupEntryViewModel row, bool enabled)
    {
        row.CanToggle = false;
        MessageText = string.Empty;
        StartupChangeResult result = await manager.SetEnabledAsync(row.Entry.Id, enabled, CancellationToken.None);

        if (result == StartupChangeResult.Declined || result == StartupChangeResult.NeedsAdministrator || result == StartupChangeResult.Failed)
        {
            row.Restore(!enabled);
            MessageText = formatter.Format(result == StartupChangeResult.Failed ? StringKeys.StartupFailed : StringKeys.StartupNeedsAdministrator, row.Name);
        }

        row.CanToggle = true;
        UpdateCount();
    }

    private void ApplyFilter()
    {
        string search = SearchText.Trim();
        string noMatches = formatter.GetString(StringKeys.StartupNoMatches);

        foreach (StartupGroupViewModel group in Groups)
        {
            List<StartupEntryViewModel> inGroup = allEntries.Where(row => row.Entry.Group == group.Group).ToList();
            group.Entries.Clear();

            foreach (StartupEntryViewModel row in inGroup.Where(row => Matches(row, search)))
                group.Entries.Add(row);

            group.HasEntries = group.Entries.Count > 0;
            group.EmptyText = inGroup.Count > 0 ? noMatches : emptyTexts[group.Group];
        }
    }

    /// <summary>
    /// Where the entry is; for a background task, the task's schedule.
    /// </summary>
    private string SourceOf(StartupEntry entry)
    {
        if (entry.Location == StartupLocation.BackgroundTask)
            return formatter.GetString(entry.Schedule is TaskSchedule schedule && scheduleKeys.TryGetValue(schedule, out string? key) ? key : StringKeys.StartupScheduleOther);

        return formatter.GetString(sourceKeys[entry.Location]);
    }

    private void UpdateCount()
    {
        CountText = formatter.Format(StringKeys.StartupCount, allEntries.Count(row => row.IsEnabled), allEntries.Count);
    }
    #endregion

    #region Partial Methods
    partial void OnSearchTextChanged(string value)
    {
        ApplyFilter();
    }
    #endregion

    #region Static Methods
    private static bool Matches(StartupEntryViewModel row, string search)
    {
        if (search.Length == 0)
            return true;

        return row.Name.Contains(search, StringComparison.CurrentCultureIgnoreCase)
            || row.Command.Contains(search, StringComparison.CurrentCultureIgnoreCase)
            || row.Publisher.Contains(search, StringComparison.CurrentCultureIgnoreCase);
    }
    #endregion
}
