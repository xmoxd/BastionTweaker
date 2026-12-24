using System.Collections.ObjectModel;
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
/// The Apps page: desktop apps and Store apps with their size, install date, last use and
/// recommendation, a search box and a filter for apps suggested to remove.
///
/// Uninstall always asks first. An app marked Keep asks with Cancel as the default and
/// says why it is recommended to keep. A desktop app's own uninstaller does the work, so
/// the row goes only when the app is gone afterwards; otherwise the page says so.
/// </summary>
public sealed partial class AppsViewModel : ObservableObject
{
    #region Constants
    private const int DaysPerWeek = 7;
    private const int DaysPerMonth = 30;
    private const int DaysPerYear = 365;
    #endregion

    #region Fields
    private readonly AppManager manager;
    private readonly RecommendationEngine engine;
    private readonly IDialogService dialogs;
    private readonly TimeProvider timeProvider;
    private readonly DisplayFormatter formatter;
    private readonly RecommendationTexts recommendationTexts;
    private readonly List<AppRowViewModel> allRows = [];
    #endregion

    #region Bindable Properties
    [ObservableProperty]
    public partial string SearchText { get; set; } = string.Empty;

    [ObservableProperty]
    public partial bool ShowSuggestedOnly { get; set; }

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
    public partial bool IsDesktopEmpty { get; set; }

    [ObservableProperty]
    public partial string DesktopEmptyText { get; set; } = string.Empty;

    [ObservableProperty]
    public partial bool IsStoreEmpty { get; set; }

    [ObservableProperty]
    public partial string StoreEmptyText { get; set; } = string.Empty;
    #endregion

    #region Properties
    public ObservableCollection<AppRowViewModel> DesktopApps { get; } = [];

    public ObservableCollection<AppRowViewModel> StoreApps { get; } = [];
    #endregion

    public AppsViewModel(AppManager manager, RecommendationEngine engine, IDialogService dialogs, ILocalizedStrings strings, TimeProvider timeProvider)
    {
        this.manager = manager;
        this.engine = engine;
        this.dialogs = dialogs;
        this.timeProvider = timeProvider;
        formatter = new DisplayFormatter(strings);
        recommendationTexts = new RecommendationTexts(formatter);
    }

    #region Public Methods
    /// <summary>
    /// Reads every app again, off the UI thread.
    /// </summary>
    public async Task LoadAsync()
    {
        IsLoading = true;
        CloseMessage();
        IReadOnlyList<(InstalledApp App, RecommendationResult Recommendation)> read;

        try
        {
            read = await Task.Run(() => manager.ReadAll().Select(app => (app, engine.ForApp(app))).ToList());
        }
        catch (InvalidOperationException exception)
        {
            ShowMessage(formatter.GetString(StringKeys.AppsLoadFailedTitle), exception.Message);
            IsLoading = false;
            return;
        }

        allRows.Clear();

        foreach ((InstalledApp app, RecommendationResult recommendation) in read)
            allRows.Add(CreateRow(app, recommendation));

        ApplyFilter();
        UpdateCount();
        IsLoading = false;
    }
    #endregion

    #region Private Methods
    private AppRowViewModel CreateRow(InstalledApp app, RecommendationResult recommendation)
    {
        string publisher = string.IsNullOrWhiteSpace(app.Publisher) ? formatter.GetString(StringKeys.AppsUnknownPublisher) : app.Publisher;
        string badge = recommendationTexts.Label(recommendation.Recommendation);
        string reason = recommendationTexts.Reason(recommendation, CatalogTarget.App);
        return new AppRowViewModel(app, publisher, DetailOf(app), LastUsedOf(app), recommendation.Recommendation, badge, reason, UninstallAsync);
    }

    private string DetailOf(InstalledApp app)
    {
        string? size = app.SizeBytes > 0 ? formatter.FormatCompactSize(app.SizeBytes.Value) : null;
        string? installed = app.InstalledOn == null ? null : formatter.FormatLongDate(app.InstalledOn.Value);

        if (size != null && installed != null)
            return formatter.Format(StringKeys.AppsSizeAndInstalled, size, installed);

        if (installed != null)
            return formatter.Format(StringKeys.AppsInstalled, installed);

        return size ?? string.Empty;
    }

    private string LastUsedOf(InstalledApp app)
    {
        if (app.LastUsed == null)
            return formatter.GetString(StringKeys.AppsLastUsedUnknown);

        DateOnly today = DateOnly.FromDateTime(timeProvider.GetLocalNow().DateTime);
        DateOnly used = DateOnly.FromDateTime(app.LastUsed.Value.ToLocalTime().DateTime);
        int days = Math.Max(0, today.DayNumber - used.DayNumber);
        string ago = days switch
        {
            0 => formatter.GetString(StringKeys.AppsToday),
            1 => formatter.GetString(StringKeys.AppsYesterday),
            < DaysPerWeek => formatter.Format(StringKeys.AppsDaysAgo, days),
            < DaysPerMonth => formatter.FormatCount(days / DaysPerWeek, StringKeys.AppsWeekAgo, StringKeys.AppsWeeksAgo),
            < DaysPerYear => formatter.FormatCount(days / DaysPerMonth, StringKeys.AppsMonthAgo, StringKeys.AppsMonthsAgo),
            _ => formatter.FormatCount(days / DaysPerYear, StringKeys.AppsYearAgo, StringKeys.AppsYearsAgo)
        };
        return formatter.Format(StringKeys.AppsLastUsed, ago);
    }

    private async Task UninstallAsync(AppRowViewModel row)
    {
        string title = formatter.Format(StringKeys.AppsUninstallTitle, row.Name);
        string confirm = formatter.GetString(StringKeys.AppsUninstallConfirm);
        string cancel = formatter.GetString(StringKeys.AppsCancel);
        bool confirmed;

        if (row.Recommendation == Recommendation.Keep)
        {
            confirmed = await dialogs.ConfirmAgainstAdviceAsync(title, formatter.Format(StringKeys.AppsKeepUninstallMessage, row.ReasonText), confirm, cancel);
        }
        else
        {
            string messageKey = row.App.Kind == AppKind.Store ? StringKeys.AppsUninstallStoreMessage : StringKeys.AppsUninstallDesktopMessage;
            confirmed = await dialogs.ConfirmAsync(title, formatter.Format(messageKey, row.Name), confirm, cancel);
        }

        if (!confirmed)
            return;

        row.IsBusy = true;
        CloseMessage();
        AppUninstallOutcome outcome = await manager.UninstallAsync(row.App.Id, CancellationToken.None);
        row.IsBusy = false;

        switch (outcome.Result)
        {
            case AppUninstallResult.Removed:
                allRows.Remove(row);
                ApplyFilter();
                UpdateCount();
                break;
            case AppUninstallResult.StillInstalled:
                ShowMessage(formatter.Format(StringKeys.AppsStillInstalledTitle, row.Name), formatter.GetString(StringKeys.AppsStillInstalledMessage));
                break;
            case AppUninstallResult.NotFound:
                await LoadAsync();
                ShowMessage(formatter.Format(StringKeys.AppsNotFoundTitle, row.Name), formatter.GetString(StringKeys.AppsNotFoundMessage));
                break;
            default:
                ShowMessage(formatter.Format(StringKeys.AppsFailedTitle, row.Name), outcome.Detail ?? string.Empty);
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

    private void ShowMessage(string title, string message)
    {
        MessageTitle = title;
        MessageText = message;
        IsMessageOpen = true;
    }

    private void ApplyFilter()
    {
        string search = SearchText.Trim();
        DesktopApps.Clear();
        StoreApps.Clear();

        foreach (AppRowViewModel row in allRows.Where(row => Matches(row, search, ShowSuggestedOnly)))
        {
            if (row.App.Kind == AppKind.Store)
                StoreApps.Add(row);
            else
                DesktopApps.Add(row);
        }

        bool filtered = search.Length > 0 || ShowSuggestedOnly;
        IsDesktopEmpty = DesktopApps.Count == 0;
        IsStoreEmpty = StoreApps.Count == 0;
        DesktopEmptyText = formatter.GetString(filtered ? StringKeys.AppsNoMatches : StringKeys.AppsNoDesktopApps);
        StoreEmptyText = formatter.GetString(filtered ? StringKeys.AppsNoMatches : StringKeys.AppsNoStoreApps);
    }

    private void UpdateCount()
    {
        long bytes = allRows.Sum(row => row.App.SizeBytes ?? 0L);
        CountText = formatter.Format(StringKeys.AppsCount, formatter.FormatCount(allRows.Count, StringKeys.AppsAppCountOne, StringKeys.AppsAppCountOther), formatter.FormatTotalSize(bytes));
    }
    #endregion

    #region Partial Methods
    partial void OnSearchTextChanged(string value)
    {
        ApplyFilter();
    }

    partial void OnShowSuggestedOnlyChanged(bool value)
    {
        ApplyFilter();
    }
    #endregion

    #region Static Methods
    private static bool Matches(AppRowViewModel row, string search, bool suggestedOnly)
    {
        if (suggestedOnly && row.Recommendation != Recommendation.SuggestedToRemove)
            return false;

        if (search.Length == 0)
            return true;

        return row.Name.Contains(search, StringComparison.CurrentCultureIgnoreCase)
            || row.Publisher.Contains(search, StringComparison.CurrentCultureIgnoreCase);
    }
    #endregion
}
