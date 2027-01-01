using System.Collections.ObjectModel;
using System.Globalization;
using Bastion.Core.Enums;
using Bastion.Core.Models;
using Bastion.Core.Services;
using Bastion.Presentation.Constants;
using Bastion.Presentation.Enums;
using Bastion.Presentation.Services;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace Bastion.Presentation.ViewModels;

/// <summary>
/// The Payments view: everything paid so far. The period cards and the month bars choose
/// what the list and "Where it went" show, and the search box narrows both by name.
/// Figma: Subscriptions - Payments.
/// </summary>
public sealed partial class SubscriptionsViewModel
{
    #region Constants
    private const int ChartMonths = 12;
    private const int WeekDays = 7;
    private const int MonthDays = 30;
    private const int PaymentsPerPage = 200;
    private const int MaximumShares = 8;
    #endregion

    #region Fields
    private IReadOnlyList<PaymentEntry> payments = [];
    private PaymentPeriod selectedPeriod = PaymentPeriod.LastThirtyDays;
    private DateOnly? selectedPaymentMonth;
    private bool arePaymentsComparable = true;
    private int shownPayments = PaymentsPerPage;
    #endregion

    #region Bindable Properties
    [ObservableProperty]
    public partial string PaymentSearch { get; set; } = string.Empty;

    [ObservableProperty]
    public partial string PaymentChartHint { get; set; } = string.Empty;

    [ObservableProperty]
    public partial string PaymentsTitle { get; set; } = string.Empty;

    [ObservableProperty]
    public partial string PaymentsTotal { get; set; } = string.Empty;

    [ObservableProperty]
    public partial string PaymentsEmptyText { get; set; } = string.Empty;

    [ObservableProperty]
    public partial bool HasMorePayments { get; set; }

    [ObservableProperty]
    public partial bool HasEstimates { get; set; }

    [ObservableProperty]
    public partial bool HasWaiting { get; set; }
    #endregion

    #region Properties
    public ObservableCollection<PaymentPeriodViewModel> PaymentPeriods { get; } = [];

    public ObservableCollection<PaymentMonthViewModel> PaymentMonths { get; } = [];

    public ObservableCollection<PaymentGroupViewModel> PaymentGroups { get; } = [];

    public ObservableCollection<PaymentShareViewModel> PaymentShares { get; } = [];

    public ObservableCollection<PaymentWaitingViewModel> PaymentsWaiting { get; } = [];
    #endregion

    #region Private Methods
    /// <summary>
    /// Shows a period's payments and leaves any chosen month.
    /// </summary>
    [RelayCommand]
    private void SelectPeriod(PaymentPeriodViewModel? period)
    {
        if (period == null)
            return;

        selectedPeriod = period.Period;
        selectedPaymentMonth = null;
        ShowPaymentsFromStart();
    }

    /// <summary>
    /// Shows one month's payments; choosing the same month again goes back to the period.
    /// </summary>
    [RelayCommand]
    private void SelectPaymentMonth(PaymentMonthViewModel? month)
    {
        if (month == null)
            return;

        selectedPaymentMonth = selectedPaymentMonth == month.Month ? null : month.Month;
        ShowPaymentsFromStart();
    }

    [RelayCommand]
    private void ShowMorePayments()
    {
        shownPayments += PaymentsPerPage;
        BuildPaymentList();
    }

    /// <summary>
    /// Records that a charge Bastion was waiting on was paid, and stays on the page.
    /// </summary>
    [RelayCommand]
    private async Task ConfirmWaitingAsync(PaymentWaitingViewModel? waiting)
    {
        Subscription? subscription = waiting == null ? null : Find(waiting.Id);

        if (subscription == null)
            return;

        Subscription paid = SubscriptionLedger.MarkPaid(subscription, Today());

        if (!await SaveAsync(Replace(paid)))
            return;

        Record(PersonalAction.MarkedPaid, paid.Name);
        ShowStatus(formatter.Format(StringKeys.SubscriptionsMarkedPaid, text.Date(paid.NextDue)));
    }

    private void ShowPaymentsFromStart()
    {
        shownPayments = PaymentsPerPage;
        BuildPaymentList();
    }

    private void BuildPayments(DateOnly today)
    {
        payments = PaymentHistory.Entries(book.Subscriptions, today);
        string currency = ChartCurrency();
        arePaymentsComparable = payments.Where(IsPayment).All(entry => ValueIn(currency, entry.Amount, entry.Currency) != null);
        PaymentChartHint = formatter.GetString(arePaymentsComparable ? StringKeys.SubscriptionsPaymentChartHint : StringKeys.SubscriptionsPaymentChartCounts);

        if (PaymentPeriods.Count == 0)
        {
            PaymentPeriods.Add(new PaymentPeriodViewModel(PaymentPeriod.Today, formatter.GetString(StringKeys.SubscriptionsPaymentsToday), "\uE8D1", 0));
            PaymentPeriods.Add(new PaymentPeriodViewModel(PaymentPeriod.LastSevenDays, formatter.GetString(StringKeys.SubscriptionsPaymentsSevenDays), "\uE787", 1));
            PaymentPeriods.Add(new PaymentPeriodViewModel(PaymentPeriod.LastThirtyDays, formatter.GetString(StringKeys.SubscriptionsPaymentsThirtyDays), "\uE81C", 3));
            PaymentPeriods.Add(new PaymentPeriodViewModel(PaymentPeriod.ThisYear, formatter.GetString(StringKeys.SubscriptionsPaymentsThisYear), "\uE9D9", 2));
            PaymentPeriods.Add(new PaymentPeriodViewModel(PaymentPeriod.Everything, formatter.GetString(StringKeys.SubscriptionsPaymentsEverything), "\uE8FD", 4));
        }

        foreach (PaymentPeriodViewModel period in PaymentPeriods)
        {
            List<PaymentEntry> paid = [.. payments.Where(entry => IsPayment(entry) && IsIn(period.Period, entry.Day, today))];
            period.TotalText = TotalText(paid);
            period.CountText = paid.Count == 0 ? formatter.GetString(StringKeys.SubscriptionsPaymentsNone) : formatter.FormatCount(paid.Count, StringKeys.SubscriptionsPaymentsCountOne, StringKeys.SubscriptionsPaymentsCount);
        }

        PaymentsWaiting.Clear();

        foreach (Subscription subscription in PaymentHistory.Waiting(book.Subscriptions, today))
            PaymentsWaiting.Add(new PaymentWaitingViewModel(subscription.Id, subscription.Name, SubscriptionText.Initial(subscription.Name), ColorOf(subscription.Id), text.JoinFacts([text.Amount(subscription.Amount, subscription.Currency), text.InDays(SubscriptionLedger.DaysUntilDue(subscription, today))]), formatter.Format(StringKeys.SubscriptionsPaymentsMarkName, subscription.Name)));

        HasWaiting = PaymentsWaiting.Count > 0;
        BuildPaymentMonths(today);
        BuildPaymentList();
    }

    private void BuildPaymentMonths(DateOnly today)
    {
        DateOnly thisMonth = new DateOnly(today.Year, today.Month, 1);
        List<(DateOnly Month, List<PaymentEntry> Paid, decimal Value)> months = [];

        for (int back = ChartMonths - 1; back >= 0; back--)
        {
            DateOnly month = thisMonth.AddMonths(-back);
            List<PaymentEntry> paid = [.. payments.Where(entry => IsPayment(entry) && IsInMonth(entry.Day, month))];
            months.Add((month, paid, Measure(paid)));
        }

        decimal largest = months.Max(month => month.Value);
        PaymentMonths.Clear();

        foreach ((DateOnly month, List<PaymentEntry> paid, decimal value) in months)
        {
            string title = month.ToString(formatter.GetString(StringKeys.SubscriptionsFormatMonth), CultureInfo.CurrentCulture);
            PaymentMonths.Add(new PaymentMonthViewModel(month, month.ToString("MMM", CultureInfo.CurrentCulture), value == 0 ? string.Empty : value.ToString("N0", CultureInfo.CurrentCulture), text.JoinFacts([title, TotalText(paid)]), largest == 0 ? 0 : (double)(value / largest)));
        }
    }

    private void BuildPaymentList()
    {
        DateOnly today = Today();
        string search = PaymentSearch.Trim();
        List<PaymentEntry> chosen = [.. payments.Where(entry => (selectedPaymentMonth == null ? IsIn(selectedPeriod, entry.Day, today) : IsInMonth(entry.Day, selectedPaymentMonth.Value)) && (search.Length == 0 || entry.Subscription.Name.Contains(search, StringComparison.CurrentCultureIgnoreCase)))];

        foreach (PaymentPeriodViewModel period in PaymentPeriods)
            period.IsSelected = selectedPaymentMonth == null && period.Period == selectedPeriod;

        foreach (PaymentMonthViewModel month in PaymentMonths)
            month.IsSelected = month.Month == selectedPaymentMonth;

        PaymentsTitle = selectedPaymentMonth == null ? PaymentPeriods.First(period => period.Period == selectedPeriod).Title : selectedPaymentMonth.Value.ToString(formatter.GetString(StringKeys.SubscriptionsFormatMonth), CultureInfo.CurrentCulture);
        PaymentsTotal = TotalText(chosen.Where(IsPayment));
        PaymentsEmptyText = chosen.Count > 0 ? string.Empty : formatter.GetString(search.Length > 0 ? StringKeys.SubscriptionsPaymentsNoMatch : StringKeys.SubscriptionsPaymentsNothing);
        HasEstimates = chosen.Any(entry => entry.Origin == PaymentOrigin.Estimated);
        HasMorePayments = chosen.Count > shownPayments;
        PaymentGroups.Clear();

        foreach (IGrouping<string, PaymentEntry> group in chosen.Take(shownPayments).GroupBy(entry => GroupTitle(entry.Day, today), StringComparer.Ordinal))
            PaymentGroups.Add(new PaymentGroupViewModel(group.Key, TotalText(chosen.Where(entry => IsPayment(entry) && string.Equals(GroupTitle(entry.Day, today), group.Key, StringComparison.Ordinal))), [.. group.Select(Row)]));

        BuildPaymentShares(chosen);
    }

    private void BuildPaymentShares(List<PaymentEntry> chosen)
    {
        List<(Subscription Subscription, List<PaymentEntry> Paid, decimal Value)> shares = [.. chosen
            .Where(IsPayment)
            .GroupBy(entry => entry.Subscription.Id)
            .Select(group => (group.First().Subscription, group.ToList(), Measure([.. group])))
            .OrderByDescending(share => share.Item3)
            .Take(MaximumShares)];
        decimal largest = shares.Count == 0 ? 0 : shares.Max(share => share.Value);
        PaymentShares.Clear();

        foreach ((Subscription subscription, List<PaymentEntry> paid, decimal value) in shares)
            PaymentShares.Add(new PaymentShareViewModel(subscription.Id, subscription.Name, SubscriptionText.Initial(subscription.Name), ColorOf(subscription.Id), TotalText(paid), largest == 0 ? 0 : (double)(value / largest)));
    }

    private PaymentRowViewModel Row(PaymentEntry entry)
    {
        bool skipped = entry.Origin == PaymentOrigin.Skipped;
        string originText = formatter.GetString(entry.Origin switch
        {
            PaymentOrigin.Renewed => StringKeys.SubscriptionsPaymentRenewed,
            PaymentOrigin.Today => StringKeys.SubscriptionsPaymentRenewsToday,
            PaymentOrigin.Estimated => StringKeys.SubscriptionsPaymentEstimated,
            PaymentOrigin.Skipped => StringKeys.SubscriptionsPaymentSkipped,
            _ => StringKeys.SubscriptionsPaymentPaid
        });
        bool isForeign = book.HomeCurrency != null && !string.Equals(book.HomeCurrency, entry.Currency, StringComparison.Ordinal);
        decimal? home = isForeign && !skipped ? ValueIn(book.HomeCurrency!, entry.Amount, entry.Currency) : null;
        return new PaymentRowViewModel(entry.Subscription.Id, entry.Subscription.Name, SubscriptionText.Initial(entry.Subscription.Name), ColorOf(entry.Subscription.Id), text.Date(entry.Day), entry.Origin, originText, skipped ? formatter.GetString(StringKeys.SubscriptionsNoDate) : text.Amount(entry.Amount, entry.Currency), home == null ? string.Empty : text.Amount(decimal.Round(home.Value, 2, MidpointRounding.AwayFromZero), book.HomeCurrency!));
    }

    private string GroupTitle(DateOnly day, DateOnly today)
    {
        int ago = today.DayNumber - day.DayNumber;

        if (ago == 0)
            return formatter.GetString(StringKeys.SubscriptionsPaymentsToday);

        if (ago == 1)
            return formatter.GetString(StringKeys.SubscriptionsPaymentsYesterday);

        if (ago is > 1 and < WeekDays)
            return formatter.GetString(StringKeys.SubscriptionsPaymentsSevenDays);

        // The week above already took some of this month's days, so its name alone would mislead.
        if (IsInMonth(day, today.AddDays(1 - WeekDays)))
            return formatter.Format(StringKeys.SubscriptionsPaymentsEarlierInMonth, day.ToString("MMMM", CultureInfo.CurrentCulture));

        return day.ToString(formatter.GetString(StringKeys.SubscriptionsFormatMonth), CultureInfo.CurrentCulture);
    }

    /// <summary>
    /// One total in the home currency when every rate is known, otherwise one per currency.
    /// </summary>
    private string TotalText(IEnumerable<PaymentEntry> entries)
    {
        IReadOnlyList<(decimal Amount, string Currency)> totals = SubscriptionText.SumByCurrency(entries.Select(entry => (entry.Amount, entry.Currency)));

        if (totals.Count == 0)
            return text.Amount(0, ChartCurrency());

        decimal? home = InHomeCurrency(totals);
        return home != null ? text.Amount(home.Value, book.HomeCurrency!) : text.Amounts(totals);
    }

    /// <summary>
    /// The currency bars are measured in: the home currency, or the most used one.
    /// </summary>
    private string ChartCurrency()
    {
        return book.HomeCurrency ?? UsedCurrencies().FirstOrDefault() ?? RegionCurrency() ?? "USD";
    }

    /// <summary>
    /// How long a bar is: the amount paid, or the number of payments when a rate is missing
    /// and amounts in different currencies cannot be compared.
    /// </summary>
    private decimal Measure(List<PaymentEntry> paid)
    {
        string currency = ChartCurrency();
        return arePaymentsComparable ? paid.Sum(entry => ValueIn(currency, entry.Amount, entry.Currency) ?? 0) : paid.Count;
    }

    /// <summary>
    /// An amount in another currency at the saved rate, or null when there is none.
    /// </summary>
    private decimal? ValueIn(string target, decimal amount, string currency)
    {
        if (string.Equals(target, currency, StringComparison.Ordinal))
            return amount;

        return string.Equals(target, book.HomeCurrency, StringComparison.Ordinal) && book.Rates.TryGetValue(currency, out decimal rate) ? amount * rate : null;
    }

    /// <summary>
    /// A subscription's colour: its place in the list, so neighbours never share one.
    /// </summary>
    private int ColorOf(Guid id)
    {
        for (int index = 0; index < book.Subscriptions.Count; index++)
        {
            if (book.Subscriptions[index].Id == id)
                return index;
        }

        return 0;
    }
    #endregion

    #region Partial Methods
    partial void OnPaymentSearchChanged(string value)
    {
        ShowPaymentsFromStart();
    }
    #endregion

    #region Static Methods
    private static bool IsPayment(PaymentEntry entry)
    {
        return entry.Origin != PaymentOrigin.Skipped;
    }

    private static bool IsInMonth(DateOnly day, DateOnly month)
    {
        return day.Year == month.Year && day.Month == month.Month;
    }

    private static bool IsIn(PaymentPeriod period, DateOnly day, DateOnly today)
    {
        int ago = today.DayNumber - day.DayNumber;

        return period switch
        {
            PaymentPeriod.Today => ago == 0,
            PaymentPeriod.LastSevenDays => ago is >= 0 and < WeekDays,
            PaymentPeriod.LastThirtyDays => ago is >= 0 and < MonthDays,
            PaymentPeriod.ThisYear => day.Year == today.Year,
            _ => true
        };
    }
    #endregion
}
