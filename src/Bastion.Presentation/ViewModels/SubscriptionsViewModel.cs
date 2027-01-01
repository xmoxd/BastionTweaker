using System.Collections.ObjectModel;
using System.Globalization;
using Bastion.Core.Enums;
using Bastion.Core.Interfaces;
using Bastion.Core.Models;
using Bastion.Core.Services;
using Bastion.Presentation.Constants;
using Bastion.Presentation.Enums;
using Bastion.Presentation.Interfaces;
using Bastion.Presentation.Services;
using Bastion.Vault.Services;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace Bastion.Presentation.ViewModels;

/// <summary>
/// The Subscriptions page. The summary cards total every cycle per month and per year in
/// each currency, and in one home currency when the user has typed its rates; Bastion
/// never looks rates up. The overview shows the subscriptions as a list, a month calendar,
/// the payments so far or insights; a subscription opens in its detail, where it can be marked as paid,
/// skipped or cancelled, and the add and edit form refuses whole card numbers.
///
/// The file is kept for the signed-in Windows user and protected for that user. When it
/// cannot be read the page says so once and changes nothing until the user adds or
/// imports a subscription. After every change the reminder list is rebuilt, so Home and
/// the Windows notifications follow.
/// </summary>
public sealed partial class SubscriptionsViewModel : ObservableObject
{
    #region Constants
    private const int DueSoonDays = 7;
    private const int TimelineDays = 30;
    private const int FirstCategoryColor = 5;
    private const int UsualChips = 2;
    private const int FewestChips = 1;
    private const int MostChips = 6;
    private const double DayHeaderHeight = 46;
    private const double ChipHeight = 24;
    private const double WideDay = 168;
    private const decimal MaximumRate = 1_000_000m;
    private const string CsvExtension = ".csv";
    #endregion

    #region Fields
    private readonly ISubscriptionStore store;
    private readonly ReminderPublisher reminders;
    private readonly IPersonalJournal journal;
    private readonly IShellLauncher shell;
    private readonly IFolderPicker files;
    private readonly ITextClipboard clipboard;
    private readonly IDialogService dialogs;
    private readonly VaultStore vault;
    private readonly IHomeRegion homeRegion;
    private readonly TimeProvider timeProvider;
    private readonly DisplayFormatter formatter;
    private readonly SubscriptionText text;
    private readonly Dictionary<DateOnly, List<CalendarCharge>> chargesByDay = [];
    private readonly Dictionary<string, string> typedRates = new Dictionary<string, string>(StringComparer.Ordinal);
    private SubscriptionBook book = new SubscriptionBook();
    private bool isLoaded;
    private bool isRefreshing;
    private DateOnly shownMonth;
    private DateOnly selectedDay;
    private int chipsPerDay = UsualChips;
    private bool showChipAmounts;
    #endregion

    #region Bindable Properties
    [ObservableProperty]
    public partial SubscriptionsScreen Screen { get; set; } = SubscriptionsScreen.Loading;

    [ObservableProperty]
    public partial int ViewIndex { get; set; }

    [ObservableProperty]
    public partial bool IsWorking { get; set; }

    [ObservableProperty]
    public partial string MonthlyText { get; set; } = string.Empty;

    [ObservableProperty]
    public partial string MonthlyDetail { get; set; } = string.Empty;

    [ObservableProperty]
    public partial string YearlyText { get; set; } = string.Empty;

    [ObservableProperty]
    public partial string YearlyDetail { get; set; } = string.Empty;

    [ObservableProperty]
    public partial string DueSoonText { get; set; } = string.Empty;

    [ObservableProperty]
    public partial string DueSoonDetail { get; set; } = string.Empty;

    [ObservableProperty]
    public partial string ActiveText { get; set; } = string.Empty;

    [ObservableProperty]
    public partial string ActiveDetail { get; set; } = string.Empty;

    /// <summary>
    /// The active subscriptions the monthly total counts; Home says "a month for 8 subscriptions".
    /// </summary>
    [ObservableProperty]
    public partial int ActiveCount { get; set; }

    [ObservableProperty]
    public partial string CountText { get; set; } = string.Empty;

    [ObservableProperty]
    public partial int SortIndex { get; set; }

    [ObservableProperty]
    public partial int StatusIndex { get; set; }

    [ObservableProperty]
    public partial int CategoryIndex { get; set; }

    [ObservableProperty]
    public partial bool HasNoMatches { get; set; }

    [ObservableProperty]
    public partial string StatusMessage { get; set; } = string.Empty;

    [ObservableProperty]
    public partial bool IsStatusOpen { get; set; }

    [ObservableProperty]
    public partial string NoticeTitle { get; set; } = string.Empty;

    [ObservableProperty]
    public partial string NoticeText { get; set; } = string.Empty;

    [ObservableProperty]
    public partial bool IsNoticeOpen { get; set; }

    [ObservableProperty]
    public partial string MonthTitle { get; set; } = string.Empty;

    [ObservableProperty]
    public partial string MonthTotal { get; set; } = string.Empty;

    [ObservableProperty]
    public partial string MonthPaidText { get; set; } = string.Empty;

    [ObservableProperty]
    public partial string MonthToComeText { get; set; } = string.Empty;

    [ObservableProperty]
    public partial string MonthProgressText { get; set; } = string.Empty;

    /// <summary>
    /// How much of the month shown is paid, from 0 to 1.
    /// </summary>
    [ObservableProperty]
    public partial double MonthProgress { get; set; }

    [ObservableProperty]
    public partial string SelectedDayDetail { get; set; } = string.Empty;

    [ObservableProperty]
    public partial string SelectedDayTitle { get; set; } = string.Empty;

    [ObservableProperty]
    public partial string DayEmptyText { get; set; } = string.Empty;

    [ObservableProperty]
    public partial string CategoryNote { get; set; } = string.Empty;

    [ObservableProperty]
    public partial string CategoryTotal { get; set; } = string.Empty;

    [ObservableProperty]
    public partial bool HasCategorySpend { get; set; }

    [ObservableProperty]
    public partial string NextThirtyTotal { get; set; } = string.Empty;

    [ObservableProperty]
    public partial bool HasTimeline { get; set; }

    [ObservableProperty]
    public partial SubscriptionEditorViewModel? Editor { get; set; }

    [ObservableProperty]
    public partial SubscriptionDetailViewModel? Detail { get; set; }

    [ObservableProperty]
    public partial string CancelTitle { get; set; } = string.Empty;

    [ObservableProperty]
    public partial string CancelText { get; set; } = string.Empty;

    [ObservableProperty]
    public partial string CancelNote { get; set; } = string.Empty;

    [ObservableProperty]
    public partial bool HomeEnabled { get; set; }

    [ObservableProperty]
    public partial string HomeCurrency { get; set; } = string.Empty;

    [ObservableProperty]
    public partial string HomeNote { get; set; } = string.Empty;

    [ObservableProperty]
    public partial string HomeError { get; set; } = string.Empty;
    #endregion

    #region Properties
    public ObservableCollection<SubscriptionRowViewModel> Rows { get; } = [];

    /// <summary>
    /// The import dialog, with the rows read before they are added.
    /// </summary>
    public SubscriptionImportViewModel Import { get; }

    public ObservableCollection<string> Categories { get; } = [];

    public ObservableCollection<CalendarDayViewModel> CalendarDays { get; } = [];

    public ObservableCollection<CalendarChargeViewModel> DayCharges { get; } = [];

    public ObservableCollection<CategorySpendViewModel> CategorySpend { get; } = [];

    public ObservableCollection<TimelineEntryViewModel> Timeline { get; } = [];

    public ObservableCollection<string> HomeCurrencyChoices { get; } = [];

    /// <summary>
    /// The home currency's place in the choices, or -1 for one typed in. The editable combo box
    /// shows its text from the selected choice, so binding this keeps the currency visible.
    /// </summary>
    public int HomeCurrencyIndex
    {
        get
        {
            return HomeCurrencyChoices.IndexOf(HomeCurrency.Trim().ToUpperInvariant());
        }
        set
        {
            if (value >= 0 && value < HomeCurrencyChoices.Count)
                HomeCurrency = HomeCurrencyChoices[value];
        }
    }

    public ObservableCollection<CurrencyRateViewModel> Rates { get; } = [];

    public IReadOnlyList<string> SortChoices { get; }

    public IReadOnlyList<string> StatusChoices { get; }

    public IReadOnlyList<string> ViewChoices { get; }

    public SubscriptionsView View
    {
        get
        {
            return (SubscriptionsView)Math.Clamp(ViewIndex, 0, 3);
        }
    }

    public bool IsListView
    {
        get
        {
            return View == SubscriptionsView.List;
        }
    }

    public bool IsCalendarView
    {
        get
        {
            return View == SubscriptionsView.Calendar;
        }
    }

    public bool IsPaymentsView
    {
        get
        {
            return View == SubscriptionsView.Payments;
        }
    }

    /// <summary>
    /// The weeks the month shown takes, so the page can share its height between them.
    /// </summary>
    public int CalendarWeeks
    {
        get
        {
            return Math.Max(1, CalendarDays.Count / 7);
        }
    }

    public bool IsInsightsView
    {
        get
        {
            return View == SubscriptionsView.Insights;
        }
    }

    /// <summary>
    /// The Payments view has its own period cards in place of the summary cards.
    /// </summary>
    public bool ShowsSummary
    {
        get
        {
            return View != SubscriptionsView.Payments;
        }
    }

    public bool HasHomeError
    {
        get
        {
            return HomeError.Length > 0;
        }
    }

    public SubscriptionBook Book
    {
        get
        {
            return book;
        }
    }

    public bool IsLoadingScreen
    {
        get
        {
            return Screen == SubscriptionsScreen.Loading;
        }
    }

    public bool IsEmptyScreen
    {
        get
        {
            return Screen == SubscriptionsScreen.Empty;
        }
    }

    public bool IsOverviewScreen
    {
        get
        {
            return Screen == SubscriptionsScreen.Overview;
        }
    }

    public bool IsEditorScreen
    {
        get
        {
            return Screen == SubscriptionsScreen.Editor;
        }
    }

    public bool IsDetailScreen
    {
        get
        {
            return Screen == SubscriptionsScreen.Detail;
        }
    }
    #endregion

    public SubscriptionsViewModel(ISubscriptionStore store, ReminderPublisher reminders, IPersonalJournal journal, IShellLauncher shell, IFolderPicker files, ITextClipboard clipboard, IDialogService dialogs, VaultStore vault, IHomeRegion homeRegion, ILocalizedStrings strings, TimeProvider timeProvider)
    {
        this.store = store;
        this.reminders = reminders;
        this.journal = journal;
        this.shell = shell;
        this.files = files;
        this.clipboard = clipboard;
        this.dialogs = dialogs;
        this.vault = vault;
        this.homeRegion = homeRegion;
        this.timeProvider = timeProvider;
        formatter = new DisplayFormatter(strings);
        text = new SubscriptionText(formatter);
        Import = new SubscriptionImportViewModel(formatter, text);
        SortChoices = [formatter.GetString(StringKeys.SubscriptionsSortDue), formatter.GetString(StringKeys.SubscriptionsSortAmount), formatter.GetString(StringKeys.SubscriptionsSortName)];
        StatusChoices = [formatter.GetString(StringKeys.SubscriptionsAllStatuses), .. Enum.GetValues<SubscriptionStatus>().Select(text.Status)];
        ViewChoices = [formatter.GetString(StringKeys.SubscriptionsViewList), formatter.GetString(StringKeys.SubscriptionsViewCalendar), formatter.GetString(StringKeys.SubscriptionsViewPayments), formatter.GetString(StringKeys.SubscriptionsViewInsights)];
        DateOnly today = Today();
        shownMonth = new DateOnly(today.Year, today.Month, 1);
        selectedDay = today;
    }

    #region Public Methods
    /// <summary>
    /// Reads the subscriptions, brings every due date up to today, and shows the overview.
    /// Called each time the page is opened.
    /// </summary>
    public async Task LoadAsync()
    {
        await EnsureLoadedAsync(true);

        if (Screen is SubscriptionsScreen.Loading or SubscriptionsScreen.Empty or SubscriptionsScreen.Overview)
            ShowOverview();
    }

    /// <summary>
    /// What Home shows in its "Due soon" card: the charges of the next seven days.
    /// </summary>
    public async Task<IReadOnlyList<(Guid Id, string Title, string When, bool IsTrial)>> DueSoonAsync()
    {
        await EnsureLoadedAsync(false);
        DateOnly today = Today();
        return [.. SubscriptionTotals.Upcoming(book.Subscriptions, today, DueSoonDays).Select(charge => DueSoonEntry(charge.Day, charge.Subscription, today))];
    }

    /// <summary>
    /// Opens one subscription's detail, as Home and the notifications do.
    /// </summary>
    public void OpenSubscription(Guid id)
    {
        Subscription? subscription = Find(id);

        if (subscription != null)
            ShowDetail(subscription);
    }

    /// <summary>
    /// Fits the calendar to the space each day has: taller days list more renewals, and
    /// wide ones show their amounts.
    /// </summary>
    public void FitCalendar(double dayWidth, double dayHeight)
    {
        int chips = Math.Clamp((int)((dayHeight - DayHeaderHeight) / ChipHeight), FewestChips, MostChips);
        bool wide = dayWidth >= WideDay;

        if (chips == chipsPerDay && wide == showChipAmounts)
            return;

        chipsPerDay = chips;
        showChipAmounts = wide;
        BuildCalendar();
    }

    /// <summary>
    /// Fills the cancel confirmation for the subscription on screen.
    /// </summary>
    public void PrepareCancel()
    {
        if (Detail == null)
            return;

        Subscription subscription = Detail.Subscription;
        CancelTitle = formatter.Format(StringKeys.SubscriptionsCancelTitle, subscription.Name);
        CancelText = formatter.Format(StringKeys.SubscriptionsCancelText, text.Date(subscription.NextDue));
        CancelNote = formatter.Format(StringKeys.SubscriptionsCancelNote, subscription.Name);
    }

    /// <summary>
    /// Cancels the subscription on screen. It stays until the period already paid for ends.
    /// </summary>
    public async Task ConfirmCancelAsync()
    {
        if (Detail == null)
            return;

        Subscription cancelled = SubscriptionLedger.Cancel(Detail.Subscription, Today());

        if (await SaveAsync(Replace(cancelled)))
        {
            Record(PersonalAction.Cancelled, cancelled.Name);
            ShowDetail(cancelled);
            ShowStatus(formatter.Format(StringKeys.SubscriptionsCancelledMessage, text.Date(cancelled.NextDue)));
        }
    }

    /// <summary>
    /// Fills the home currency dialog from the saved choice and rates.
    /// </summary>
    public void PrepareHomeCurrency()
    {
        HomeError = string.Empty;
        typedRates.Clear();

        foreach (KeyValuePair<string, decimal> rate in book.Rates)
            typedRates[rate.Key] = rate.Value.ToString("0.######", CultureInfo.CurrentCulture);

        List<string> used = UsedCurrencies();
        string? region = RegionCurrency();
        HomeCurrencyChoices.Clear();

        foreach (string currency in (region == null ? used : [region, .. used]).Concat(["EUR", "USD", "GBP"]).Distinct(StringComparer.Ordinal))
            HomeCurrencyChoices.Add(currency);

        HomeEnabled = book.HomeCurrency != null;
        isRefreshing = true;
        HomeCurrency = book.HomeCurrency ?? region ?? (used.Count > 0 ? used[0] : "EUR");
        isRefreshing = false;
        OnPropertyChanged(nameof(HomeCurrencyIndex));
        BuildRates();
    }

    /// <summary>
    /// Saves the home currency and the typed rates. Returns false, with
    /// <see cref="HomeError"/> set, when a rate is not a number above zero.
    /// </summary>
    public async Task<bool> SaveHomeCurrencyAsync()
    {
        HomeError = string.Empty;
        KeepTypedRates();
        Dictionary<string, decimal> rates = new Dictionary<string, decimal>(StringComparer.Ordinal);

        foreach (KeyValuePair<string, string> typed in typedRates)
        {
            if (typed.Value.Trim().Length == 0)
                continue;

            if (!SubscriptionEditorViewModel.TryParseAmount(typed.Value, out decimal rate) || rate <= 0 || rate > MaximumRate)
            {
                HomeError = formatter.GetString(StringKeys.SubscriptionsRateInvalid);
                return false;
            }

            rates[typed.Key] = rate;
        }

        string home = HomeCurrency.Trim().ToUpperInvariant();

        if (HomeEnabled && !SubscriptionRules.IsCurrencyCode(home))
        {
            HomeError = formatter.GetString(StringKeys.SubscriptionsRateInvalid);
            return false;
        }

        rates.Remove(home);
        return await SaveAsync(book with { HomeCurrency = HomeEnabled ? home : null, KeepCurrenciesApart = !HomeEnabled, Rates = rates });
    }

    /// <summary>
    /// Opens the import dialog empty, ready for a file or pasted rows.
    /// </summary>
    public void StartImport()
    {
        Import.Clear();
    }

    /// <summary>
    /// Reads a CSV file the user picks into the import dialog. Nothing is added yet.
    /// </summary>
    public async Task ChooseImportFileAsync()
    {
        string? path = await files.PickFileAsync();

        if (path == null)
            return;

        string fileName = Path.GetFileName(path);
        CsvDraftResult result;

        try
        {
            result = await Task.Run(() => SubscriptionCsv.ReadDrafts(store.ReadTextFile(path, SubscriptionCsv.MaximumCharacters)));
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or InvalidOperationException)
        {
            Import.Clear();
            Import.ShowError(formatter.Format(StringKeys.SubscriptionsImportFailed, fileName, exception.Message));
            return;
        }

        Import.Load(result, fileName);
    }

    /// <summary>
    /// Reads rows copied from Excel or Google Sheets, or CSV text, into the import dialog.
    /// </summary>
    public async Task PasteImportRowsAsync()
    {
        string? pasted = await clipboard.GetTextAsync();

        if (string.IsNullOrWhiteSpace(pasted))
        {
            Import.Clear();
            Import.ShowError(formatter.GetString(StringKeys.SubscriptionsImportNothingPasted));
            return;
        }

        Import.Load(SubscriptionCsv.ReadDrafts(pasted), formatter.GetString(StringKeys.SubscriptionsImportPasted));
    }

    /// <summary>
    /// Saves a CSV with the column names and one example row, to fill in and import.
    /// </summary>
    public async Task SaveTemplateAsync()
    {
        string? path = await files.PickSaveFileAsync(formatter.GetString(StringKeys.SubscriptionsTemplateFileName), CsvExtension);

        if (path == null)
            return;

        string fileName = Path.GetFileName(path);
        string message;

        try
        {
            await Task.Run(() => store.WriteTextFile(path, SubscriptionCsv.Template()));
            message = formatter.Format(StringKeys.SubscriptionsTemplateSaved, fileName);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or InvalidOperationException)
        {
            message = formatter.Format(StringKeys.SubscriptionsExportFailed, fileName, exception.Message);
        }

        Import.ShowMessage(message);
        ShowStatus(message);
    }

    /// <summary>
    /// Adds the ticked rows that are ready. Subscriptions already in the list stay as they
    /// are. Returns false when nothing was added, so the dialog stays open.
    /// </summary>
    public async Task<bool> FinishImportAsync()
    {
        List<Subscription> ready = Import.ReadySubscriptions();

        if (ready.Count == 0 || !Import.CanImport)
            return false;

        int room = Math.Max(0, SubscriptionRules.MaximumSubscriptions - book.Subscriptions.Count);
        HashSet<Guid> taken = [.. book.Subscriptions.Select(subscription => subscription.Id)];
        List<Subscription> added = [];

        foreach (Subscription subscription in ready.Take(room))
        {
            Subscription fresh = taken.Contains(subscription.Id) ? subscription with { Id = Guid.NewGuid() } : subscription;
            taken.Add(fresh.Id);
            added.Add(fresh);
        }

        string source = Import.Source;

        if (added.Count == 0)
        {
            ShowStatus(formatter.Format(StringKeys.SubscriptionsImportedNone, source));
            return true;
        }

        List<Subscription> merged = [.. SubscriptionLedger.RefreshAll([.. book.Subscriptions, .. added], Today())];

        if (!await SaveAsync(book with { Subscriptions = merged }))
            return true;

        Record(PersonalAction.Imported, source);
        ShowOverview();
        ShowStatus(formatter.Format(StringKeys.SubscriptionsImported, formatter.FormatCount(added.Count, StringKeys.SubscriptionsCountOne, StringKeys.SubscriptionsCount), source));
        return true;
    }

    /// <summary>
    /// Writes every subscription to a CSV file the user picks.
    /// </summary>
    public async Task ExportCsvAsync()
    {
        string? path = await files.PickSaveFileAsync(formatter.GetString(StringKeys.SubscriptionsExportFileName), CsvExtension);

        if (path == null)
            return;

        string fileName = Path.GetFileName(path);
        string csv = SubscriptionCsv.Export(book.Subscriptions);

        try
        {
            await Task.Run(() => store.WriteTextFile(path, csv));
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or InvalidOperationException)
        {
            ShowStatus(formatter.Format(StringKeys.SubscriptionsExportFailed, fileName, exception.Message));
            return;
        }

        Record(PersonalAction.Exported, fileName);
        ShowStatus(formatter.Format(StringKeys.SubscriptionsExported, formatter.FormatCount(book.Subscriptions.Count, StringKeys.SubscriptionsCountOne, StringKeys.SubscriptionsCount), fileName));
    }
    #endregion

    #region Private Methods
    [RelayCommand]
    private void Add()
    {
        Editor = new SubscriptionEditorViewModel(null, CategoryNames(), UsedCurrencies(), VaultItems(), text, Today());
        Screen = SubscriptionsScreen.Editor;
    }

    [RelayCommand]
    private void Open(SubscriptionRowViewModel? row)
    {
        if (row != null)
            OpenSubscription(row.Id);
    }

    [RelayCommand]
    private void OpenTimelineEntry(TimelineEntryViewModel? entry)
    {
        if (entry != null)
            OpenSubscription(entry.Id);
    }

    [RelayCommand]
    private void OpenPayment(PaymentRowViewModel? payment)
    {
        if (payment != null)
            OpenSubscription(payment.Id);
    }

    [RelayCommand]
    private void OpenPaymentShare(PaymentShareViewModel? share)
    {
        if (share != null)
            OpenSubscription(share.Id);
    }

    [RelayCommand]
    private void OpenCharge(CalendarChargeViewModel? charge)
    {
        if (charge != null)
            OpenSubscription(charge.Subscription.Id);
    }

    [RelayCommand]
    private void OpenChargeManagePage(CalendarChargeViewModel? charge)
    {
        if (charge != null && charge.HasManagePage)
            shell.OpenWebPage(charge.Subscription.ManageUrl);
    }

    [RelayCommand]
    private void OpenManagePage()
    {
        if (Detail != null && Detail.HasManagePage)
            shell.OpenWebPage(Detail.Subscription.ManageUrl);
    }

    [RelayCommand]
    private void Edit()
    {
        if (Detail == null)
            return;

        Editor = new SubscriptionEditorViewModel(Detail.Subscription, CategoryNames(), UsedCurrencies(), VaultItems(), text, Today());
        Screen = SubscriptionsScreen.Editor;
    }

    [RelayCommand]
    private async Task SaveEditorAsync()
    {
        if (Editor == null)
            return;

        Subscription? built = Editor.TryBuild(Today());

        if (built == null)
            return;

        bool isNew = Editor.IsNew;
        IsWorking = true;
        bool saved = await SaveAsync(Replace(built));
        IsWorking = false;

        if (!saved)
            return;

        Record(isNew ? PersonalAction.Created : PersonalAction.Changed, built.Name);
        Editor = null;

        if (isNew)
        {
            ShowOverview();
        }
        else
        {
            ShowDetail(built);
        }
    }

    [RelayCommand]
    private void CancelEditor()
    {
        Subscription? original = Editor?.Original;
        Editor = null;

        if (original != null)
        {
            ShowDetail(Find(original.Id) ?? original);
        }
        else
        {
            ShowOverview();
        }
    }

    [RelayCommand]
    private void Back()
    {
        Editor = null;
        Detail = null;
        ShowOverview();
    }

    [RelayCommand]
    private async Task MarkPaidAsync()
    {
        if (Detail == null || !Detail.CanMarkPaid)
            return;

        Subscription paid = SubscriptionLedger.MarkPaid(Detail.Subscription, Today());

        if (!await SaveAsync(Replace(paid)))
            return;

        Record(PersonalAction.MarkedPaid, paid.Name);
        ShowDetail(paid);
        ShowStatus(formatter.Format(StringKeys.SubscriptionsMarkedPaid, text.Date(paid.NextDue)));
    }

    [RelayCommand]
    private async Task SkipAsync()
    {
        if (Detail == null || !Detail.CanSkip)
            return;

        Subscription skipped = SubscriptionLedger.Skip(Detail.Subscription, Today());

        if (!await SaveAsync(Replace(skipped)))
            return;

        Record(PersonalAction.Skipped, skipped.Name);
        ShowDetail(skipped);
        ShowStatus(formatter.Format(StringKeys.SubscriptionsSkippedCharge, text.Date(skipped.NextDue)));
    }

    [RelayCommand]
    private async Task DeleteAsync()
    {
        if (Detail == null)
            return;

        Subscription subscription = Detail.Subscription;
        bool confirmed = await dialogs.ConfirmAsync(formatter.Format(StringKeys.SubscriptionsDeleteTitle, subscription.Name), formatter.GetString(StringKeys.SubscriptionsDeleteText), formatter.GetString(StringKeys.SubscriptionsDeleteConfirm), formatter.GetString(StringKeys.SubscriptionsDialogCancel));

        if (!confirmed)
            return;

        if (!await SaveAsync(book with { Subscriptions = [.. book.Subscriptions.Where(item => item.Id != subscription.Id)] }))
            return;

        Record(PersonalAction.Deleted, subscription.Name);
        Detail = null;
        ShowOverview();
    }

    [RelayCommand]
    private void PreviousMonth()
    {
        shownMonth = shownMonth.AddMonths(-1);
        selectedDay = shownMonth;
        BuildCalendar();
    }

    [RelayCommand]
    private void NextMonth()
    {
        shownMonth = shownMonth.AddMonths(1);
        selectedDay = shownMonth;
        BuildCalendar();
    }

    [RelayCommand]
    private void GoToToday()
    {
        DateOnly today = Today();
        shownMonth = new DateOnly(today.Year, today.Month, 1);
        selectedDay = today;
        BuildCalendar();
    }

    [RelayCommand]
    private void SelectDay(CalendarDayViewModel? day)
    {
        if (day == null)
            return;

        selectedDay = day.Date;

        foreach (CalendarDayViewModel cell in CalendarDays)
            cell.IsSelected = cell.Date == selectedDay;

        BuildDay();
    }

    [RelayCommand]
    private void CloseStatus()
    {
        IsStatusOpen = false;
    }

    [RelayCommand]
    private void CloseNotice()
    {
        IsNoticeOpen = false;
    }

    private async Task EnsureLoadedAsync(bool reload)
    {
        if (isLoaded && !reload)
            return;

        DateOnly today = Today();
        (SubscriptionBook? loaded, string? problem) = await Task.Run(() =>
        {
            try
            {
                SubscriptionBook? read = store.Load(out string? reason);
                return (read, reason);
            }
            catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or InvalidOperationException)
            {
                return ((SubscriptionBook?)null, (string?)exception.Message);
            }
        });

        if (loaded == null)
        {
            if (!isLoaded)
            {
                book = new SubscriptionBook();
                ShowNotice(formatter.GetString(StringKeys.SubscriptionsUnreadableTitle), formatter.Format(StringKeys.SubscriptionsUnreadableText, problem ?? string.Empty));
            }

            isLoaded = true;
            Rebuild();
            return;
        }

        isLoaded = true;
        List<Subscription> refreshed = [.. SubscriptionLedger.RefreshAll(loaded.Subscriptions, today)];
        book = HomeCurrencies.Settle(loaded with { Subscriptions = refreshed }, homeRegion.CurrencyCode());

        if (!refreshed.SequenceEqual(loaded.Subscriptions))
        {
            try
            {
                await Task.Run(() => store.Save(book));
                await Task.Run(reminders.Publish);
            }
            catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or InvalidOperationException)
            {
                // The renewals are shown either way; they are saved with the next change.
            }
        }

        Rebuild();
    }

    private async Task<bool> SaveAsync(SubscriptionBook updated)
    {
        updated = HomeCurrencies.Settle(updated, homeRegion.CurrencyCode());

        try
        {
            await Task.Run(() => store.Save(updated));
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or InvalidOperationException)
        {
            ShowNotice(formatter.GetString(StringKeys.SubscriptionsCouldNotSaveTitle), formatter.Format(StringKeys.SubscriptionsCouldNotSave, exception.Message));
            return false;
        }

        book = updated;
        IsNoticeOpen = false;
        await Task.Run(reminders.Publish);
        Rebuild();
        return true;
    }

    private SubscriptionBook Replace(Subscription subscription)
    {
        List<Subscription> list = [.. book.Subscriptions];
        int index = list.FindIndex(item => item.Id == subscription.Id);

        if (index < 0)
        {
            list.Add(subscription);
        }
        else
        {
            list[index] = subscription;
        }

        return book with { Subscriptions = list };
    }

    private Subscription? Find(Guid id)
    {
        return book.Subscriptions.FirstOrDefault(subscription => subscription.Id == id);
    }

    private void ShowOverview()
    {
        Screen = book.Subscriptions.Count == 0 ? SubscriptionsScreen.Empty : SubscriptionsScreen.Overview;
    }

    private void ShowDetail(Subscription subscription)
    {
        Detail = new SubscriptionDetailViewModel(subscription, text, Today(), VaultItemText(subscription.VaultItemId), ColorOf(subscription.Id));
        Screen = SubscriptionsScreen.Detail;
    }

    private void Rebuild()
    {
        DateOnly today = Today();
        BuildSummary(today);
        BuildList(today);
        BuildCalendar();
        BuildPayments(today);
        BuildInsights(today);
    }

    private void BuildSummary(DateOnly today)
    {
        SubscriptionSummary summary = SubscriptionTotals.Summarise(book, today);
        string none = formatter.GetString(StringKeys.SubscriptionsNoDate);
        bool oneTotal = book.HomeCurrency != null && summary.HomeMonthly != null && summary.MissingRates.Count == 0;

        if (summary.PerCurrency.Count == 0)
        {
            MonthlyText = none;
            YearlyText = none;
            MonthlyDetail = string.Empty;
            YearlyDetail = string.Empty;
        }
        else if (oneTotal)
        {
            List<CurrencyTotal> foreign = [.. summary.PerCurrency.Where(total => !string.Equals(total.Currency, book.HomeCurrency, StringComparison.Ordinal))];
            MonthlyText = text.Amount(summary.HomeMonthly!.Value, book.HomeCurrency!);
            YearlyText = text.Amount(summary.HomeYearly!.Value, book.HomeCurrency!);
            MonthlyDetail = IncludesDetail([.. foreign.Select(total => (total.Monthly, total.Currency))]);
            YearlyDetail = IncludesDetail([.. foreign.Select(total => (total.Yearly, total.Currency))]);
        }
        else
        {
            CurrencyTotal first = summary.PerCurrency[0];
            List<CurrencyTotal> others = [.. summary.PerCurrency.Skip(1)];
            MonthlyText = text.Amount(first.Monthly, first.Currency);
            YearlyText = text.Amount(first.Yearly, first.Currency);
            MonthlyDetail = TotalDetail([.. others.Select(total => (total.Monthly, total.Currency))], summary);
            YearlyDetail = TotalDetail([.. others.Select(total => (total.Yearly, total.Currency))], summary);
        }

        IReadOnlyList<(DateOnly Day, Subscription Subscription)> soon = SubscriptionTotals.Upcoming(book.Subscriptions, today, DueSoonDays);
        DueSoonText = soon.Count == 0 ? formatter.GetString(StringKeys.SubscriptionsNothingDue) : formatter.FormatCount(soon.Count, StringKeys.SubscriptionsRenewalsOne, StringKeys.SubscriptionsRenewals);
        IReadOnlyList<(decimal Amount, string Currency)> soonTotals = SubscriptionText.SumByCurrency(soon.Select(charge => (charge.Subscription.Amount, charge.Subscription.Currency)));
        decimal? soonHome = InHomeCurrency(soonTotals);
        DueSoonDetail = soonHome != null ? text.Amount(soonHome.Value, book.HomeCurrency!) : text.Amounts(soonTotals);

        int trials = book.Subscriptions.Count(subscription => subscription.Status == SubscriptionStatus.FreeTrial);
        int paused = book.Subscriptions.Count(subscription => subscription.Status == SubscriptionStatus.Paused);
        int cancelled = book.Subscriptions.Count(subscription => subscription.Status == SubscriptionStatus.Cancelled);
        int running = summary.ActiveCount + trials + paused;
        ActiveCount = summary.ActiveCount;
        ActiveText = running.ToString("N0", CultureInfo.CurrentCulture);
        ActiveDetail = text.JoinFacts([
            trials > 0 ? formatter.FormatCount(trials, StringKeys.SubscriptionsActiveTrialsOne, StringKeys.SubscriptionsActiveTrials) : string.Empty,
            paused > 0 ? formatter.Format(StringKeys.SubscriptionsActivePaused, paused) : string.Empty,
            cancelled > 0 ? formatter.Format(StringKeys.SubscriptionsActiveCancelled, cancelled) : string.Empty]);
    }

    /// <summary>
    /// Per-currency totals with no home currency, or with a rate still missing.
    /// </summary>
    private string TotalDetail(List<(decimal Amount, string Currency)> others, SubscriptionSummary summary)
    {
        if (book.HomeCurrency != null && summary.MissingRates.Count > 0)
            return formatter.Format(StringKeys.SubscriptionsAddRateForTotal, text.JoinAnd(summary.MissingRates));

        return others.Count == 0 ? string.Empty : formatter.Format(StringKeys.SubscriptionsAndMore, text.Amounts(others));
    }

    /// <summary>
    /// The other currencies inside a home-currency total, as "Includes 139.99 USD at 3.6725".
    /// </summary>
    private string IncludesDetail(List<(decimal Amount, string Currency)> foreign)
    {
        if (foreign.Count == 0)
            return string.Empty;

        List<string> parts = [.. foreign.Select(entry => formatter.Format(StringKeys.SubscriptionsAmountAtRate, text.Amount(entry.Amount, entry.Currency), book.Rates[entry.Currency].ToString("0.######", CultureInfo.CurrentCulture)))];
        return formatter.Format(StringKeys.SubscriptionsIncludes, text.JoinAnd(parts));
    }

    private decimal? InHomeCurrency(IReadOnlyList<(decimal Amount, string Currency)> amounts)
    {
        if (book.HomeCurrency == null || amounts.Count == 0)
            return null;

        decimal total = 0;

        foreach ((decimal amount, string currency) in amounts)
        {
            decimal rate;

            if (string.Equals(currency, book.HomeCurrency, StringComparison.Ordinal))
                rate = 1m;
            else if (!book.Rates.TryGetValue(currency, out rate))
                return null;

            total += amount * rate;
        }

        return decimal.Round(total, 2, MidpointRounding.AwayFromZero);
    }

    private void BuildList(DateOnly today)
    {
        isRefreshing = true;
        List<string> names = CategoryNames();
        string? chosen = CategoryIndex > 0 && CategoryIndex < Categories.Count ? Categories[CategoryIndex] : null;

        if (!Categories.Skip(1).SequenceEqual(names) || Categories.Count == 0)
        {
            Categories.Clear();
            Categories.Add(formatter.GetString(StringKeys.SubscriptionsAllCategories));

            foreach (string name in names)
                Categories.Add(name);

            CategoryIndex = chosen == null ? 0 : Math.Max(0, Categories.IndexOf(chosen));
        }

        isRefreshing = false;
        string? category = CategoryIndex > 0 && CategoryIndex < Categories.Count ? Categories[CategoryIndex] : null;
        SubscriptionStatus? status = StatusIndex > 0 ? (SubscriptionStatus)(StatusIndex - 1) : null;
        IEnumerable<Subscription> shown = book.Subscriptions.Where(subscription => (status == null || subscription.Status == status) && (category == null || string.Equals(subscription.Category, category, StringComparison.OrdinalIgnoreCase)));
        Rows.Clear();

        foreach (Subscription subscription in SubscriptionTotals.Sort(shown, (SubscriptionSort)Math.Clamp(SortIndex, 0, 2)))
            Rows.Add(new SubscriptionRowViewModel(subscription, text, today, ColorOf(subscription.Id)));

        CountText = formatter.FormatCount(Rows.Count, StringKeys.SubscriptionsCountOne, StringKeys.SubscriptionsCount);
        HasNoMatches = book.Subscriptions.Count > 0 && Rows.Count == 0;
    }

    private void BuildCalendar()
    {
        DateOnly today = Today();
        int offset = ((int)shownMonth.DayOfWeek + 6) % 7;
        DateOnly first = shownMonth.AddDays(-offset);
        int weeks = (int)Math.Ceiling((offset + DateTime.DaysInMonth(shownMonth.Year, shownMonth.Month)) / 7.0);
        DateOnly last = first.AddDays((weeks * 7) - 1);

        if (selectedDay < first || selectedDay > last)
            selectedDay = shownMonth;

        chargesByDay.Clear();

        foreach (CalendarCharge charge in SubscriptionCalendar.ChargesBetween(book.Subscriptions, first, last, today))
        {
            if (!chargesByDay.TryGetValue(charge.Day, out List<CalendarCharge>? list))
            {
                list = [];
                chargesByDay[charge.Day] = list;
            }

            list.Add(charge);
        }

        CalendarDays.Clear();

        for (DateOnly day = first; day <= last; day = day.AddDays(1))
        {
            List<CalendarCharge> charges = chargesByDay.TryGetValue(day, out List<CalendarCharge>? found) ? found : [];
            List<CalendarChipViewModel> chips = [.. charges.Take(chipsPerDay).Select(charge => new CalendarChipViewModel(charge.Kind == ChargeKind.Ends ? formatter.Format(StringKeys.SubscriptionsChipEnds, charge.Subscription.Name) : charge.Subscription.Name, charge.Kind, ColorOf(charge.Subscription.Id), showChipAmounts && IsCharge(charge) ? text.Amount(charge.Amount, charge.Subscription.Currency) : string.Empty))];
            string more = charges.Count > chipsPerDay ? formatter.Format(StringKeys.SubscriptionsMoreOnDay, charges.Count - chipsPerDay) : string.Empty;
            CalendarDayViewModel cell = new CalendarDayViewModel(day, day.Month == shownMonth.Month, day == today, chips, DayTotal(charges), more);
            cell.IsSelected = day == selectedDay;
            CalendarDays.Add(cell);
        }

        MonthTitle = shownMonth.ToString(formatter.GetString(StringKeys.SubscriptionsFormatMonth), CultureInfo.CurrentCulture);
        OnPropertyChanged(nameof(CalendarWeeks));
        BuildMonthProgress();
        BuildDay();
    }

    /// <summary>
    /// What the month shown costs, and how much of it is already paid.
    /// </summary>
    private void BuildMonthProgress()
    {
        List<CalendarCharge> charges = [.. chargesByDay.Where(day => day.Key.Year == shownMonth.Year && day.Key.Month == shownMonth.Month).SelectMany(day => day.Value).Where(IsCharge)];
        List<CalendarCharge> paid = [.. charges.Where(charge => charge.Kind == ChargeKind.Paid)];
        string currency = ChartCurrency();
        // Without a rate for every currency the amounts cannot be added up, so payments are counted.
        bool comparable = charges.All(charge => ValueIn(currency, charge.Amount, charge.Subscription.Currency) != null);
        decimal all = comparable ? charges.Sum(charge => ValueIn(currency, charge.Amount, charge.Subscription.Currency) ?? 0) : charges.Count;
        decimal done = comparable ? paid.Sum(charge => ValueIn(currency, charge.Amount, charge.Subscription.Currency) ?? 0) : paid.Count;
        MonthTotal = formatter.Format(StringKeys.SubscriptionsMonthTotal, ChargesText(charges));
        MonthPaidText = ChargesText(paid);
        MonthToComeText = ChargesText([.. charges.Where(charge => charge.Kind != ChargeKind.Paid)]);
        MonthProgress = all == 0 ? 0 : (double)(done / all);
        MonthProgressText = charges.Count == 0 ? formatter.GetString(StringKeys.SubscriptionsPaymentsNone) : formatter.Format(StringKeys.SubscriptionsMonthProgress, paid.Count, charges.Count);
    }

    private string ChargesText(IReadOnlyList<CalendarCharge> charges)
    {
        IReadOnlyList<(decimal Amount, string Currency)> totals = SubscriptionText.SumByCurrency(charges.Select(charge => (charge.Amount, charge.Subscription.Currency)));

        if (totals.Count == 0)
            return text.Amount(0, ChartCurrency());

        decimal? home = InHomeCurrency(totals);
        return home != null ? text.Amount(home.Value, book.HomeCurrency!) : text.Amounts(totals);
    }

    /// <summary>
    /// The day's charges as one number, when they can be added up in one currency.
    /// </summary>
    private string DayTotal(List<CalendarCharge> charges)
    {
        IReadOnlyList<(decimal Amount, string Currency)> totals = SubscriptionText.SumByCurrency(charges.Where(IsCharge).Select(charge => (charge.Amount, charge.Subscription.Currency)));
        decimal? total = InHomeCurrency(totals) ?? (book.HomeCurrency == null && totals.Count == 1 ? totals[0].Amount : null);
        return total == null ? string.Empty : total.Value.ToString("N2", CultureInfo.CurrentCulture);
    }

    private void BuildDay()
    {
        SelectedDayTitle = selectedDay.ToString(formatter.GetString(StringKeys.SubscriptionsFormatDayTitle), CultureInfo.CurrentCulture);
        DayCharges.Clear();
        List<CalendarCharge> due = chargesByDay.TryGetValue(selectedDay, out List<CalendarCharge>? charges) ? [.. charges.Where(IsCharge)] : [];
        int away = selectedDay.DayNumber - Today().DayNumber;
        SelectedDayDetail = text.JoinFacts([due.Count == 0 ? string.Empty : ChargesText(due), away >= 0 ? text.InDays(away) : formatter.FormatPlural(-away, StringKeys.SubscriptionsDaysAgoOne, StringKeys.SubscriptionsDaysAgo, -away)]);

        if (charges != null)
        {
            foreach (CalendarCharge charge in charges)
                DayCharges.Add(new CalendarChargeViewModel(charge.Subscription, SubscriptionText.Initial(charge.Subscription.Name), ColorOf(charge.Subscription.Id), IsCharge(charge) ? text.Amount(charge.Amount, charge.Subscription.Currency) : string.Empty, Describe(charge), text.JoinFacts([charge.Subscription.PaymentMethod, formatter.GetString(charge.Subscription.RenewsAutomatically ? StringKeys.SubscriptionsRenewsAutomatically : StringKeys.SubscriptionsDoesNotRenew)])));
        }

        DayEmptyText = formatter.GetString(DayCharges.Count > 0 ? StringKeys.SubscriptionsNothingElseDue : StringKeys.SubscriptionsNothingDueDay);
    }

    private string Describe(CalendarCharge charge)
    {
        Subscription subscription = charge.Subscription;

        return charge.Kind switch
        {
            ChargeKind.FirstCharge when subscription.RenewsAutomatically => formatter.Format(StringKeys.SubscriptionsDayFirstCharge, text.Amount(subscription.Amount, subscription.Currency), text.EveryPhrase(subscription.Cycle)),
            ChargeKind.FirstCharge => formatter.GetString(StringKeys.SubscriptionsDayTrialEnds),
            ChargeKind.Ends => formatter.GetString(StringKeys.SubscriptionsDayEnds),
            ChargeKind.Paid => formatter.Format(StringKeys.SubscriptionsDayPaid, text.Amount(charge.Amount, subscription.Currency)),
            ChargeKind.Skipped => formatter.GetString(StringKeys.SubscriptionsDaySkipped),
            _ => formatter.Format(StringKeys.SubscriptionsDayRenewal, text.AmountPerCycle(subscription.Amount, subscription.Currency, subscription.Cycle))
        };
    }

    private void BuildInsights(DateOnly today)
    {
        CategorySpend.Clear();
        List<Subscription> counting = [.. book.Subscriptions.Where(SubscriptionTotals.Counts)];
        string? home = book.HomeCurrency != null && SubscriptionRules.IsCurrencyCode(book.HomeCurrency) ? book.HomeCurrency : null;
        string currency;
        List<(string Category, decimal Monthly)> spend = [];

        if (counting.Count == 0)
        {
            currency = home ?? string.Empty;
            CategoryNote = formatter.GetString(StringKeys.SubscriptionsNothingToChart);
        }
        else if (home != null)
        {
            currency = home;
            List<string> used = [];

            foreach (Subscription subscription in counting)
            {
                decimal? rate = string.Equals(subscription.Currency, home, StringComparison.Ordinal) ? 1m : book.Rates.TryGetValue(subscription.Currency, out decimal typed) ? typed : null;

                if (rate == null)
                    continue;

                if (!string.Equals(subscription.Currency, home, StringComparison.Ordinal) && !used.Contains(subscription.Currency))
                    used.Add(subscription.Currency);

                spend.Add((subscription.Category, SubscriptionTotals.Monthly(subscription) * rate.Value));
            }

            List<string> rateTexts = [.. used.Order(StringComparer.Ordinal).Select(code => formatter.Format(StringKeys.SubscriptionsRateText, code, book.Rates[code].ToString("0.######", CultureInfo.CurrentCulture), home))];
            CategoryNote = rateTexts.Count switch
            {
                0 => formatter.Format(StringKeys.SubscriptionsByCategoryIn, home),
                1 => formatter.Format(StringKeys.SubscriptionsByCategoryRate, home, rateTexts[0]),
                _ => formatter.Format(StringKeys.SubscriptionsByCategoryRates, home, text.JoinAnd(rateTexts))
            };
            List<string> missing = [.. counting.Select(subscription => subscription.Currency).Distinct(StringComparer.Ordinal).Where(code => !string.Equals(code, home, StringComparison.Ordinal) && !book.Rates.ContainsKey(code))];

            if (missing.Count > 0)
                CategoryNote = text.JoinFacts([CategoryNote, formatter.Format(StringKeys.SubscriptionsInAllMissing, text.JoinAnd(missing))]);
        }
        else
        {
            currency = SubscriptionTotals.Summarise(book, today).PerCurrency[0].Currency;
            List<string> others = [.. counting.Select(subscription => subscription.Currency).Distinct(StringComparer.Ordinal).Where(code => !string.Equals(code, currency, StringComparison.Ordinal)).Order(StringComparer.Ordinal)];
            spend.AddRange(counting.Where(subscription => string.Equals(subscription.Currency, currency, StringComparison.Ordinal)).Select(subscription => (subscription.Category, SubscriptionTotals.Monthly(subscription))));
            CategoryNote = others.Count == 0 ? formatter.Format(StringKeys.SubscriptionsByCategoryIn, currency) : formatter.Format(StringKeys.SubscriptionsByCategoryLeftOut, currency, text.JoinAnd(others));
        }

        List<(string Name, decimal Amount)> bars = [.. spend
            .GroupBy(entry => entry.Category.Trim().Length == 0 ? formatter.GetString(StringKeys.SubscriptionsNoCategory) : entry.Category.Trim(), StringComparer.OrdinalIgnoreCase)
            .Select(group => (group.Key, decimal.Round(group.Sum(entry => entry.Monthly), 2, MidpointRounding.AwayFromZero)))
            .OrderByDescending(entry => entry.Item2)
            .ThenBy(entry => entry.Key, StringComparer.CurrentCultureIgnoreCase)];
        decimal largest = bars.Count == 0 ? 0 : bars.Max(entry => entry.Amount);

        foreach ((string name, decimal amount) in bars)
            CategorySpend.Add(new CategorySpendViewModel(name, text.Amount(amount, currency), largest == 0 ? 0 : (double)(amount / largest), FirstCategoryColor + CategorySpend.Count));

        HasCategorySpend = CategorySpend.Count > 0;
        CategoryTotal = HasCategorySpend ? text.Amount(bars.Sum(entry => entry.Amount), currency) : string.Empty;

        Timeline.Clear();
        IReadOnlyList<(DateOnly Day, Subscription Subscription)> upcoming = SubscriptionTotals.Upcoming(book.Subscriptions, today, TimelineDays);

        foreach ((DateOnly day, Subscription subscription) in upcoming)
        {
            bool isFirst = subscription.Status == SubscriptionStatus.FreeTrial && day == subscription.NextDue;
            Timeline.Add(new TimelineEntryViewModel(subscription.Id, text.DayMonth(day), isFirst ? formatter.Format(StringKeys.SubscriptionsTimelineFirstCharge, subscription.Name) : subscription.Name, text.Amount(subscription.Amount, subscription.Currency), isFirst, ColorOf(subscription.Id)));
        }

        HasTimeline = Timeline.Count > 0;
        NextThirtyTotal = HasTimeline ? text.JoinFacts(SubscriptionText.SumByCurrency(upcoming.Select(charge => (charge.Subscription.Amount, charge.Subscription.Currency))).Select(total => text.Amount(total.Amount, total.Currency))) : formatter.GetString(StringKeys.SubscriptionsNothingNext30);
    }

    private void BuildRates()
    {
        string home = HomeCurrency.Trim().ToUpperInvariant();
        Rates.Clear();

        foreach (string currency in UsedCurrencies().Where(code => !string.Equals(code, home, StringComparison.Ordinal)))
        {
            string shown = typedRates.TryGetValue(currency, out string? typed) && typed.Trim().Length > 0 ? typed : FixedRateText(currency, home);
            CurrencyRateViewModel rate = new CurrencyRateViewModel(currency, formatter.Format(StringKeys.SubscriptionsRateFrom, currency), shown);
            rate.HomeCurrency = home;
            Rates.Add(rate);
        }

        HomeNote = formatter.Format(StringKeys.SubscriptionsHomeNote, home);
    }

    private string? RegionCurrency()
    {
        string? code = homeRegion.CurrencyCode();
        return code != null && SubscriptionRules.IsCurrencyCode(code) ? code : null;
    }

    private void KeepTypedRates()
    {
        foreach (CurrencyRateViewModel rate in Rates)
            typedRates[rate.Currency] = rate.RateText;
    }

    private List<string> CategoryNames()
    {
        return [.. book.Subscriptions.Select(subscription => subscription.Category.Trim()).Where(name => name.Length > 0).Distinct(StringComparer.OrdinalIgnoreCase).Order(StringComparer.CurrentCultureIgnoreCase)];
    }

    private List<string> UsedCurrencies()
    {
        return [.. book.Subscriptions.GroupBy(subscription => subscription.Currency, StringComparer.Ordinal).OrderByDescending(group => group.Count()).ThenBy(group => group.Key, StringComparer.Ordinal).Select(group => group.Key)];
    }

    private List<(Guid Id, string Title)>? VaultItems()
    {
        if (!vault.IsUnlocked || vault.Session == null)
            return null;

        return [.. vault.Session.Entries.OrderBy(entry => entry.Title, StringComparer.CurrentCultureIgnoreCase).Select(entry => (entry.Id, entry.Title))];
    }

    private string VaultItemText(Guid? id)
    {
        if (id == null)
            return formatter.GetString(StringKeys.SubscriptionsVaultNone);

        if (!vault.IsUnlocked || vault.Session == null)
            return formatter.GetString(StringKeys.SubscriptionsVaultLocked);

        string? title = vault.Session.Entries.FirstOrDefault(entry => entry.Id == id)?.Title;
        return title ?? formatter.GetString(StringKeys.SubscriptionsVaultMissing);
    }

    private (Guid Id, string Title, string When, bool IsTrial) DueSoonEntry(DateOnly day, Subscription subscription, DateOnly today)
    {
        bool isTrial = subscription.Status == SubscriptionStatus.FreeTrial;
        string title = isTrial ? formatter.Format(StringKeys.SubscriptionsHomeTrialEnds, subscription.Name) : text.JoinFacts([subscription.Name, text.Amount(subscription.Amount, subscription.Currency)]);
        return (subscription.Id, title, text.InDays(day.DayNumber - today.DayNumber), isTrial);
    }

    private void Record(PersonalAction action, string subject)
    {
        try
        {
            journal.Write(new PersonalChange { Id = Guid.NewGuid().ToString("N"), Area = PersonalArea.Subscription, Action = action, Subject = subject, At = timeProvider.GetUtcNow() });
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or InvalidOperationException)
        {
            // History is a record; failing to write it never stops the action.
        }
    }

    private void ShowStatus(string message)
    {
        StatusMessage = message;
        IsStatusOpen = true;
    }

    private void ShowNotice(string title, string message)
    {
        NoticeTitle = title;
        NoticeText = message;
        IsNoticeOpen = true;
    }

    private DateOnly Today()
    {
        return DateOnly.FromDateTime(timeProvider.GetLocalNow().Date);
    }
    #endregion

    #region Partial Methods
    partial void OnScreenChanged(SubscriptionsScreen value)
    {
        OnPropertyChanged(nameof(IsLoadingScreen));
        OnPropertyChanged(nameof(IsEmptyScreen));
        OnPropertyChanged(nameof(IsOverviewScreen));
        OnPropertyChanged(nameof(IsEditorScreen));
        OnPropertyChanged(nameof(IsDetailScreen));
    }

    partial void OnViewIndexChanged(int value)
    {
        OnPropertyChanged(nameof(View));
        OnPropertyChanged(nameof(IsListView));
        OnPropertyChanged(nameof(IsCalendarView));
        OnPropertyChanged(nameof(IsPaymentsView));
        OnPropertyChanged(nameof(ShowsSummary));
        OnPropertyChanged(nameof(IsInsightsView));
    }

    partial void OnSortIndexChanged(int value)
    {
        if (!isRefreshing)
            BuildList(Today());
    }

    partial void OnStatusIndexChanged(int value)
    {
        if (!isRefreshing)
            BuildList(Today());
    }

    partial void OnCategoryIndexChanged(int value)
    {
        if (!isRefreshing)
            BuildList(Today());
    }

    partial void OnHomeCurrencyChanged(string value)
    {
        OnPropertyChanged(nameof(HomeCurrencyIndex));

        if (isRefreshing)
            return;

        KeepTypedRates();
        BuildRates();
    }

    partial void OnHomeErrorChanged(string value)
    {
        OnPropertyChanged(nameof(HasHomeError));
    }
    #endregion

    #region Static Methods
    /// <summary>
    /// A charge that costs something: not skipped, and not just the day one ends.
    /// </summary>
    private static bool IsCharge(CalendarCharge charge)
    {
        return charge.Kind is not (ChargeKind.Ends or ChargeKind.Skipped);
    }

    private static string FixedRateText(string currency, string home)
    {
        if (!SubscriptionRules.IsCurrencyCode(home))
            return string.Empty;

        decimal? fixedRate = CurrencyPegs.Rate(currency, home);
        return fixedRate == null ? string.Empty : fixedRate.Value.ToString("0.######", CultureInfo.CurrentCulture);
    }
    #endregion
}
