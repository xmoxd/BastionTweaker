using System.Collections.ObjectModel;
using System.ComponentModel;
using Bastion.Core.Enums;
using Bastion.Core.Models;
using Bastion.Core.Services;
using Bastion.Presentation.Constants;
using Bastion.Presentation.Interfaces;
using Bastion.Presentation.Models;
using Bastion.Presentation.Services;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace Bastion.Presentation.ViewModels;

/// <summary>
/// The Built-in Windows apps tab of Apps: the apps that came with Windows, in three groups
/// (suggested to remove, ticked at first; your choice; the rest), the apps Bastion removed
/// with Restore, a banner when removed apps came back after a Windows update, and the note
/// on the apps that are never removed.
///
/// Remove always asks first and says what happens: the app goes for every account and for
/// new accounts, its files stay, how to get it back, and that a big Windows update can bring
/// it back. A restore point is made first only when the person ticks the box. Afterwards each
/// app is checked and every one that is still there is named with the reason.
/// </summary>
public sealed partial class BuiltInAppsViewModel : ObservableObject
{
    #region Constants
    private const int NamedNeverRemoved = 8;
    #endregion

    #region Static Fields
    private static readonly Dictionary<string, string> reasonKeys = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
    {
        ["Clipchamp.Clipchamp"] = StringKeys.BuiltInAppsReasonClipchamp,
        ["Microsoft.BingNews"] = StringKeys.BuiltInAppsReasonNews,
        ["Microsoft.MicrosoftSolitaireCollection"] = StringKeys.BuiltInAppsReasonSolitaire,
        ["Microsoft.WindowsFeedbackHub"] = StringKeys.BuiltInAppsReasonFeedbackHub,
        ["Microsoft.GamingApp"] = StringKeys.BuiltInAppsReasonXbox,
        ["Microsoft.YourPhone"] = StringKeys.BuiltInAppsReasonPhoneLink
    };
    #endregion

    #region Fields
    private readonly BuiltInAppManager manager;
    private readonly IDialogService dialogs;
    private readonly IShellLauncher shell;
    private readonly DisplayFormatter formatter;
    private readonly RecommendationTexts recommendationTexts;
    private readonly List<BuiltInAppRowViewModel> allRows = [];
    #endregion

    #region Bindable Properties
    [ObservableProperty]
    public partial string SearchText { get; set; } = string.Empty;

    [ObservableProperty]
    public partial string CountText { get; set; } = string.Empty;

    [ObservableProperty]
    public partial string MessageTitle { get; set; } = string.Empty;

    [ObservableProperty]
    public partial string MessageText { get; set; } = string.Empty;

    [ObservableProperty]
    public partial bool IsMessageOpen { get; set; }

    [ObservableProperty]
    public partial bool IsLoading { get; set; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasCameBack))]
    public partial int CameBackCount { get; set; }

    [ObservableProperty]
    public partial string CameBackTitle { get; set; } = string.Empty;

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(RemoveSelectedCommand))]
    public partial int SelectedCount { get; set; }

    [ObservableProperty]
    public partial string SuggestedDetailText { get; set; } = string.Empty;

    [ObservableProperty]
    public partial bool HasSuggested { get; set; }

    [ObservableProperty]
    public partial bool HasChoice { get; set; }

    [ObservableProperty]
    public partial bool HasOther { get; set; }

    [ObservableProperty]
    public partial bool HasRemoved { get; set; }

    [ObservableProperty]
    public partial bool IsListEmpty { get; set; }

    [ObservableProperty]
    public partial string EmptyText { get; set; } = string.Empty;
    #endregion

    #region Properties
    public ObservableCollection<BuiltInAppRowViewModel> SuggestedApps { get; } = [];

    public ObservableCollection<BuiltInAppRowViewModel> ChoiceApps { get; } = [];

    public ObservableCollection<BuiltInAppRowViewModel> OtherApps { get; } = [];

    public ObservableCollection<BuiltInAppRowViewModel> RemovedApps { get; } = [];

    public string NeverRemovedText { get; }

    public bool HasCameBack
    {
        get
        {
            return CameBackCount > 0;
        }
    }
    #endregion

    public BuiltInAppsViewModel(BuiltInAppManager manager, IDialogService dialogs, IShellLauncher shell, ILocalizedStrings strings)
    {
        this.manager = manager;
        this.dialogs = dialogs;
        this.shell = shell;
        formatter = new DisplayFormatter(strings);
        recommendationTexts = new RecommendationTexts(formatter);
        NeverRemovedText = NeverRemovedNote();
    }

    #region Public Methods
    /// <summary>
    /// Reads every built-in app again, off the UI thread.
    /// </summary>
    public async Task LoadAsync()
    {
        IsLoading = true;
        CloseMessage();
        IReadOnlyList<BuiltInAppState> states;

        try
        {
            states = await Task.Run(manager.ReadAll);
        }
        catch (InvalidOperationException exception)
        {
            ShowMessage(formatter.GetString(StringKeys.BuiltInAppsLoadFailedTitle), exception.Message);
            IsLoading = false;
            return;
        }

        foreach (BuiltInAppRowViewModel row in allRows)
            row.PropertyChanged -= OnRowPropertyChanged;

        allRows.Clear();

        foreach (BuiltInAppState state in states)
        {
            BuiltInAppRowViewModel row = CreateRow(state);
            row.PropertyChanged += OnRowPropertyChanged;
            allRows.Add(row);
        }

        CameBackCount = allRows.Count(row => row.IsCameBack);
        CameBackTitle = CameBackCount == 0 ? string.Empty : formatter.FormatCount(CameBackCount, StringKeys.BuiltInAppsCameBackTitleOne, StringKeys.BuiltInAppsCameBackTitle);
        ApplyFilter();
        UpdateCounts();
        IsLoading = false;
    }
    #endregion

    #region Private Methods
    private BuiltInAppRowViewModel CreateRow(BuiltInAppState state)
    {
        BuiltInAppDefinition definition = state.Definition;
        string? publisher = state.Package?.Publisher ?? state.Removal?.Publisher;
        Recommendation recommendation = definition.Group == BuiltInAppGroup.SuggestedToRemove ? Recommendation.SuggestedToRemove : Recommendation.YourChoice;
        string reason = formatter.GetString(reasonKeys.GetValueOrDefault(definition.PackageName, StringKeys.BuiltInAppsReasonOther));
        BuiltInAppRowViewModel row = new BuiltInAppRowViewModel(
            state,
            string.IsNullOrWhiteSpace(publisher) ? formatter.GetString(StringKeys.AppsUnknownPublisher) : publisher,
            DetailOf(state),
            StateOf(state),
            recommendation,
            recommendationTexts.Label(recommendation),
            reason,
            RemoveRowAsync,
            RestoreAsync);
        row.IsSelected = state.Status != BuiltInAppStatus.Removed && (definition.Group == BuiltInAppGroup.SuggestedToRemove || state.Status == BuiltInAppStatus.CameBack);
        return row;
    }

    private string DetailOf(BuiltInAppState state)
    {
        if (state.Status == BuiltInAppStatus.Removed)
            return state.Removal == null ? string.Empty : formatter.Format(StringKeys.BuiltInAppsRemovedOn, formatter.FormatLongDate(state.Removal.RemovedAt));

        long? size = state.Package?.SizeBytes;
        return size > 0 ? formatter.Format(StringKeys.BuiltInAppsCameWithWindows, formatter.FormatCompactSize(size.Value)) : formatter.GetString(StringKeys.BuiltInAppsCameWithWindowsNoSize);
    }

    private string StateOf(BuiltInAppState state)
    {
        if (state.Status == BuiltInAppStatus.CameBack)
            return formatter.GetString(StringKeys.BuiltInAppsCameBack);

        if (state.Package != null && !state.Package.IsInstalled)
            return formatter.GetString(StringKeys.BuiltInAppsNewAccountsOnly);

        return string.Empty;
    }

    private string NeverRemovedNote()
    {
        IReadOnlyList<ProtectedPackage> packages = BuiltInAppCatalog.NeverRemoved;
        string names = string.Join(formatter.GetString(StringKeys.BuiltInAppsNameSeparator), packages.Take(NamedNeverRemoved).Select(package => package.Name));
        return formatter.Format(StringKeys.BuiltInAppsNeverRemoved, names, Math.Max(0, packages.Count - NamedNeverRemoved));
    }

    private Task RemoveRowAsync(BuiltInAppRowViewModel row)
    {
        return RemoveAsync([row]);
    }

    [RelayCommand(CanExecute = nameof(HasSelection))]
    private Task RemoveSelectedAsync()
    {
        return RemoveAsync(allRows.Where(row => row.IsSelected && row.State.Status != BuiltInAppStatus.Removed).ToList());
    }

    [RelayCommand]
    private Task RemoveAgainAsync()
    {
        return RemoveAsync(allRows.Where(row => row.IsCameBack).ToList());
    }

    private bool HasSelection()
    {
        return SelectedCount > 0;
    }

    private async Task RemoveAsync(List<BuiltInAppRowViewModel> rows)
    {
        if (rows.Count == 0)
            return;

        ConfirmChoice choice = await dialogs.ConfirmWithOptionAsync(
            rows.Count == 1 ? formatter.Format(StringKeys.BuiltInAppsRemoveTitle, rows[0].Name) : formatter.Format(StringKeys.BuiltInAppsRemoveManyTitle, rows.Count),
            rows.Count == 1 ? formatter.GetString(StringKeys.BuiltInAppsRemoveMessage) : formatter.Format(StringKeys.BuiltInAppsRemoveManyMessage, string.Join(formatter.GetString(StringKeys.BuiltInAppsNameSeparator), rows.Select(row => row.Name))),
            formatter.GetString(rows.Count == 1 ? StringKeys.BuiltInAppsRemoveDetail : StringKeys.BuiltInAppsRemoveManyDetail),
            formatter.GetString(StringKeys.BuiltInAppsRestorePointOption),
            formatter.GetString(StringKeys.BuiltInAppsRestorePointNote),
            formatter.GetString(StringKeys.BuiltInAppsRemoveConfirm),
            formatter.GetString(StringKeys.BuiltInAppsCancel));

        if (!choice.Confirmed)
            return;

        foreach (BuiltInAppRowViewModel row in rows)
            row.IsBusy = true;

        CloseMessage();
        BuiltInRemovalReport report = await manager.RemoveAsync(rows.Select(row => row.PackageName).ToList(), choice.IsOptionChecked, formatter.GetString(StringKeys.BuiltInAppsRestorePointDescription), CancellationToken.None);
        await LoadAsync();

        if (report.RestorePointFailed)
        {
            ShowMessage(formatter.GetString(StringKeys.BuiltInAppsRestorePointFailedTitle), report.RestorePointDetail ?? formatter.GetString(StringKeys.BuiltInAppsNoReason));
            return;
        }

        List<BuiltInRemovalOutcome> failed = report.Outcomes.Where(outcome => outcome.Result != BuiltInRemovalResult.Removed).ToList();

        if (failed.Count == 0)
            return;

        string title = formatter.FormatCount(failed.Count, StringKeys.BuiltInAppsRemoveFailedTitleOne, StringKeys.BuiltInAppsRemoveFailedTitle);
        ShowMessage(title, string.Join(Environment.NewLine, failed.Select(FailureLine)));
    }

    private string FailureLine(BuiltInRemovalOutcome outcome)
    {
        string reason;

        if (outcome.Result == BuiltInRemovalResult.StillPresent)
            reason = formatter.GetString(StringKeys.BuiltInAppsStillPresent);
        else
            reason = string.IsNullOrWhiteSpace(outcome.Detail) ? formatter.GetString(StringKeys.BuiltInAppsNoReason) : outcome.Detail;

        return formatter.Format(StringKeys.BuiltInAppsFailedLine, outcome.Name, reason);
    }

    private async Task RestoreAsync(BuiltInAppRowViewModel row)
    {
        row.IsBusy = true;
        CloseMessage();
        BuiltInRestoreOutcome outcome = await manager.RestoreAsync(row.PackageName, CancellationToken.None);
        row.IsBusy = false;

        switch (outcome.Result)
        {
            case BuiltInRestoreResult.Restored:
                await LoadAsync();
                break;
            case BuiltInRestoreResult.FilesGone when outcome.StoreLink != null:
                shell.OpenAppLink(outcome.StoreLink);
                ShowMessage(formatter.Format(StringKeys.BuiltInAppsStoreOpenedTitle, row.Name), formatter.GetString(StringKeys.BuiltInAppsStoreOpenedMessage));
                break;
            case BuiltInRestoreResult.FilesGone:
                ShowMessage(formatter.Format(StringKeys.BuiltInAppsStoreOpenedTitle, row.Name), formatter.GetString(StringKeys.BuiltInAppsNoStorePageMessage));
                break;
            default:
                ShowMessage(formatter.Format(StringKeys.BuiltInAppsRestoreFailedTitle, row.Name), string.IsNullOrWhiteSpace(outcome.Detail) ? formatter.GetString(StringKeys.BuiltInAppsNoReason) : outcome.Detail);
                break;
        }
    }

    [RelayCommand]
    private void CloseMessage()
    {
        IsMessageOpen = false;
        MessageTitle = string.Empty;
        MessageText = string.Empty;
    }

    [RelayCommand]
    private void DismissCameBack()
    {
        CameBackCount = 0;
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
        SuggestedApps.Clear();
        ChoiceApps.Clear();
        OtherApps.Clear();
        RemovedApps.Clear();

        foreach (BuiltInAppRowViewModel row in allRows.Where(row => Matches(row, search)))
        {
            if (row.State.Status == BuiltInAppStatus.Removed)
                RemovedApps.Add(row);
            else if (row.State.Definition.Group == BuiltInAppGroup.SuggestedToRemove)
                SuggestedApps.Add(row);
            else if (row.State.Definition.Group == BuiltInAppGroup.YourChoice)
                ChoiceApps.Add(row);
            else
                OtherApps.Add(row);
        }

        HasSuggested = SuggestedApps.Count > 0;
        HasChoice = ChoiceApps.Count > 0;
        HasOther = OtherApps.Count > 0;
        HasRemoved = RemovedApps.Count > 0;
        IsListEmpty = !HasSuggested && !HasChoice && !HasOther;
        EmptyText = formatter.GetString(search.Length > 0 ? StringKeys.BuiltInAppsNoMatches : StringKeys.BuiltInAppsEmpty);
        SuggestedDetailText = GroupDetail(SuggestedApps);
    }

    private void UpdateCounts()
    {
        List<BuiltInAppRowViewModel> present = allRows.Where(row => row.State.Status != BuiltInAppStatus.Removed).ToList();
        long bytes = present.Sum(row => row.State.Package?.SizeBytes ?? 0L);
        CountText = formatter.Format(StringKeys.BuiltInAppsCount, formatter.FormatCount(present.Count, StringKeys.BuiltInAppsAppCountOne, StringKeys.BuiltInAppsAppCountOther), formatter.FormatTotalSize(bytes));
        UpdateSelectedCount();
    }

    private void UpdateSelectedCount()
    {
        SelectedCount = allRows.Count(row => row.IsSelected && row.State.Status != BuiltInAppStatus.Removed);
    }

    private string GroupDetail(ObservableCollection<BuiltInAppRowViewModel> rows)
    {
        long bytes = rows.Sum(row => row.State.Package?.SizeBytes ?? 0L);
        return formatter.Format(StringKeys.BuiltInAppsGroupDetail, formatter.FormatCount(rows.Count, StringKeys.AppsAppCountOne, StringKeys.AppsAppCountOther), formatter.FormatTotalSize(bytes));
    }
    #endregion

    #region Partial Methods
    partial void OnSearchTextChanged(string value)
    {
        ApplyFilter();
    }
    #endregion

    #region Event Handlers
    private void OnRowPropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (string.Equals(e.PropertyName, nameof(BuiltInAppRowViewModel.IsSelected), StringComparison.Ordinal))
            UpdateSelectedCount();
    }
    #endregion

    #region Static Methods
    private static bool Matches(BuiltInAppRowViewModel row, string search)
    {
        if (search.Length == 0)
            return true;

        return row.Name.Contains(search, StringComparison.CurrentCultureIgnoreCase)
            || row.Publisher.Contains(search, StringComparison.CurrentCultureIgnoreCase);
    }
    #endregion
}
