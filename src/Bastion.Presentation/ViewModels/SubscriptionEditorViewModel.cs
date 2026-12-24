using System.Globalization;
using Bastion.Core.Enums;
using Bastion.Core.Models;
using Bastion.Core.Services;
using Bastion.Presentation.Constants;
using Bastion.Presentation.Services;
using CommunityToolkit.Mvvm.ComponentModel;

namespace Bastion.Presentation.ViewModels;

/// <summary>
/// The add and edit form for one subscription. The payment method is a label only: anything
/// that looks like a whole card number is refused as it is typed and Save stays off. Saving
/// an edit through <see cref="TryBuild"/> records a price change when the amount changes and
/// moves the status the way the ledger does, so cancelling keeps the paid period and
/// resuming a paused subscription does not charge for the paused time.
/// </summary>
public sealed partial class SubscriptionEditorViewModel : ObservableObject
{
    #region Constants
    private const int WeeklyIndex = 0;
    private const int MonthlyIndex = 1;
    private const int QuarterlyIndex = 2;
    private const int YearlyIndex = 3;
    private const int CustomIndex = 4;
    private const string SecureScheme = "https://";
    #endregion

    #region Static Fields
    private static readonly SubscriptionStatus[] statuses = [SubscriptionStatus.Active, SubscriptionStatus.FreeTrial, SubscriptionStatus.Paused, SubscriptionStatus.Cancelled, SubscriptionStatus.Expired];
    private static readonly CycleUnit[] customUnits = [CycleUnit.Day, CycleUnit.Week, CycleUnit.Month];
    private static readonly string[] commonCurrencies = ["USD", "EUR", "GBP", "JPY", "CHF", "CAD", "AUD", "SEK", "NOK", "DKK", "PLN", "INR", "AED", "SAR"];
    private static readonly string[] commonCategories = ["Entertainment", "Music", "News", "Cloud and software", "Health and fitness", "Games", "Shopping", "Utilities"];
    #endregion

    #region Fields
    private readonly Subscription? original;
    private readonly DisplayFormatter formatter;
    private readonly List<Guid?> vaultIds = [];
    #endregion

    #region Bindable Properties
    [ObservableProperty]
    public partial string Name { get; set; } = string.Empty;

    [ObservableProperty]
    public partial string AmountText { get; set; } = string.Empty;

    [ObservableProperty]
    public partial string Currency { get; set; } = "USD";

    [ObservableProperty]
    public partial int CycleIndex { get; set; } = MonthlyIndex;

    [ObservableProperty]
    public partial string EveryText { get; set; } = "2";

    [ObservableProperty]
    public partial int UnitIndex { get; set; } = 2;

    [ObservableProperty]
    public partial DateTimeOffset? NextDue { get; set; }

    [ObservableProperty]
    public partial DateTimeOffset? StartDate { get; set; }

    [ObservableProperty]
    public partial int StatusIndex { get; set; }

    [ObservableProperty]
    public partial DateTimeOffset? TrialEnds { get; set; }

    [ObservableProperty]
    public partial string Category { get; set; } = string.Empty;

    [ObservableProperty]
    public partial string PaymentMethod { get; set; } = string.Empty;

    [ObservableProperty]
    public partial bool RenewsAutomatically { get; set; } = true;

    [ObservableProperty]
    public partial bool RemindSevenDays { get; set; }

    [ObservableProperty]
    public partial bool RemindThreeDays { get; set; } = true;

    [ObservableProperty]
    public partial bool RemindOneDay { get; set; }

    [ObservableProperty]
    public partial bool RemindSameDay { get; set; }

    [ObservableProperty]
    public partial string ManageUrl { get; set; } = string.Empty;

    [ObservableProperty]
    public partial int VaultIndex { get; set; }

    [ObservableProperty]
    public partial string Notes { get; set; } = string.Empty;

    [ObservableProperty]
    public partial string PaymentError { get; set; } = string.Empty;

    [ObservableProperty]
    public partial string ErrorText { get; set; } = string.Empty;

    [ObservableProperty]
    public partial bool IsCustomCycle { get; set; }

    [ObservableProperty]
    public partial bool IsTrial { get; set; }

    [ObservableProperty]
    public partial bool CanSave { get; set; } = true;
    #endregion

    #region Properties
    public Subscription? Original
    {
        get
        {
            return original;
        }
    }

    public bool IsNew
    {
        get
        {
            return original == null;
        }
    }

    public string Title { get; }

    public IReadOnlyList<string> CycleChoices { get; }

    public IReadOnlyList<string> UnitChoices { get; }

    public IReadOnlyList<string> StatusChoices { get; }

    public IReadOnlyList<string> CurrencyChoices { get; }

    public IReadOnlyList<string> CategoryChoices { get; }

    /// <summary>
    /// The currency's place in the choices, or -1 for one typed in. An editable combo box
    /// shows its text from the selected choice, so binding this keeps the currency visible
    /// when the form opens.
    /// </summary>
    public int CurrencyIndex
    {
        get
        {
            return IndexOf(CurrencyChoices, Currency, StringComparison.OrdinalIgnoreCase);
        }
        set
        {
            if (value >= 0 && value < CurrencyChoices.Count)
                Currency = CurrencyChoices[value];
        }
    }

    /// <summary>
    /// The category's place in the choices, or -1 for one typed in or none.
    /// </summary>
    public int CategoryIndex
    {
        get
        {
            return IndexOf(CategoryChoices, Category, StringComparison.CurrentCultureIgnoreCase);
        }
        set
        {
            if (value >= 0 && value < CategoryChoices.Count)
                Category = CategoryChoices[value];
        }
    }

    public IReadOnlyList<string> VaultChoices { get; }

    public bool HasPaymentError
    {
        get
        {
            return PaymentError.Length > 0;
        }
    }

    public bool HasError
    {
        get
        {
            return ErrorText.Length > 0;
        }
    }
    #endregion

    /// <summary>
    /// Opens the form. <paramref name="vaultItems"/> is null while the vault is locked; a
    /// linked item is then kept as it is and shown without its name.
    /// </summary>
    public SubscriptionEditorViewModel(Subscription? original, IReadOnlyList<string> categories, IReadOnlyList<string> currencies, IReadOnlyList<(Guid Id, string Title)>? vaultItems, SubscriptionText text, DateOnly today)
    {
        this.original = original;
        formatter = text.Formatter;
        Title = original == null ? formatter.GetString(StringKeys.SubscriptionsAddTitle) : formatter.Format(StringKeys.SubscriptionsEditTitle, original.Name);
        CycleChoices = [formatter.GetString(StringKeys.SubscriptionsCycleWeekly), formatter.GetString(StringKeys.SubscriptionsCycleMonthly), formatter.GetString(StringKeys.SubscriptionsCycleChoiceQuarterly), formatter.GetString(StringKeys.SubscriptionsCycleYearly), formatter.GetString(StringKeys.SubscriptionsCycleChoiceEvery)];
        UnitChoices = [formatter.GetString(StringKeys.SubscriptionsUnitDays), formatter.GetString(StringKeys.SubscriptionsUnitWeeks), formatter.GetString(StringKeys.SubscriptionsUnitMonths)];
        StatusChoices = [.. statuses.Select(text.Status)];
        CurrencyChoices = [.. currencies.Concat(commonCurrencies).Distinct(StringComparer.Ordinal)];
        CategoryChoices = [.. categories.Concat(commonCategories).Distinct(StringComparer.CurrentCultureIgnoreCase)];
        VaultChoices = BuildVaultChoices(original?.VaultItemId, vaultItems);

        if (original == null)
        {
            NextDue = ToPicker(today.AddMonths(1));
            StartDate = ToPicker(today);
            Currency = currencies.Count > 0 ? currencies[0] : "USD";
        }
        else
        {
            Fill(original);
        }
    }

    #region Public Methods
    /// <summary>
    /// Builds the subscription the form describes, or returns null and sets
    /// <see cref="ErrorText"/> when something is missing or not valid.
    /// </summary>
    public Subscription? TryBuild(DateOnly today)
    {
        ErrorText = string.Empty;

        if (HasPaymentError)
            return null;

        if (!TryParseAmount(AmountText, out decimal amount))
            return Fail(formatter.GetString(StringKeys.SubscriptionsAmountInvalid));

        BillingCycle? cycle = SelectedCycle();

        if (cycle == null)
            return Fail(formatter.Format(StringKeys.SubscriptionsEveryInvalid, BillingCycle.MaximumEvery(customUnits[Math.Clamp(UnitIndex, 0, customUnits.Length - 1)])));

        if (NextDue == null)
            return Fail(formatter.GetString(StringKeys.SubscriptionsNeedsDueDate));

        SubscriptionStatus status = statuses[Math.Clamp(StatusIndex, 0, statuses.Length - 1)];

        if (status == SubscriptionStatus.FreeTrial && TrialEnds == null)
            return Fail(formatter.GetString(StringKeys.SubscriptionsNeedsTrialEnd));

        DateOnly next = DateOnly.FromDateTime(NextDue.Value.Date);
        int anchor = original != null && original.NextDue == next && original.Cycle == cycle ? original.AnchorDay : next.Day;
        Subscription result = (original ?? new Subscription()) with
        {
            Name = Name.Trim(),
            Currency = Currency.Trim().ToUpperInvariant(),
            Cycle = cycle,
            NextDue = next,
            AnchorDay = anchor,
            StartDate = StartDate == null ? null : DateOnly.FromDateTime(StartDate.Value.Date),
            TrialEndsOn = status == SubscriptionStatus.FreeTrial ? DateOnly.FromDateTime(TrialEnds!.Value.Date) : original?.TrialEndsOn,
            Category = Category.Trim(),
            PaymentMethod = PaymentMethod.Trim(),
            RenewsAutomatically = RenewsAutomatically,
            Reminders = SelectedReminders(),
            ManageUrl = WithScheme(ManageUrl.Trim()),
            Notes = Notes.Trim(),
            VaultItemId = vaultIds[Math.Clamp(VaultIndex, 0, vaultIds.Count - 1)]
        };

        if (original == null)
        {
            result = result with { Amount = amount, Status = status, PausedOn = status == SubscriptionStatus.Paused ? today : null, CancelledOn = status == SubscriptionStatus.Cancelled ? today : null };

            if (status == SubscriptionStatus.Cancelled)
                result = result with { RenewsAutomatically = false };
        }
        else
        {
            result = SubscriptionLedger.ChangeAmount(result, amount, today);
            result = SubscriptionLedger.ChangeStatus(result, status, today);
        }

        List<string> problems = SubscriptionRules.Problems(result);

        if (problems.Count > 0)
            return Fail(string.Join(' ', problems));

        return result;
    }
    #endregion

    #region Private Methods
    private void Fill(Subscription subscription)
    {
        Name = subscription.Name;
        AmountText = subscription.Amount.ToString("0.00##", CultureInfo.CurrentCulture);
        Currency = subscription.Currency;
        SetCycle(subscription.Cycle);
        NextDue = ToPicker(subscription.NextDue);
        StartDate = subscription.StartDate == null ? null : ToPicker(subscription.StartDate.Value);
        StatusIndex = Math.Max(0, Array.IndexOf(statuses, subscription.Status));
        TrialEnds = subscription.TrialEndsOn == null ? null : ToPicker(subscription.TrialEndsOn.Value);
        Category = subscription.Category;
        PaymentMethod = subscription.PaymentMethod;
        RenewsAutomatically = subscription.RenewsAutomatically;
        RemindSevenDays = subscription.Reminders.Contains(7);
        RemindThreeDays = subscription.Reminders.Contains(3);
        RemindOneDay = subscription.Reminders.Contains(1);
        RemindSameDay = subscription.Reminders.Contains(0);
        ManageUrl = subscription.ManageUrl;
        Notes = subscription.Notes;
        VaultIndex = subscription.VaultItemId == null ? 0 : Math.Max(0, vaultIds.IndexOf(subscription.VaultItemId));
    }

    private void SetCycle(BillingCycle cycle)
    {
        if (cycle == BillingCycle.Weekly)
        {
            CycleIndex = WeeklyIndex;
        }
        else if (cycle == BillingCycle.Monthly)
        {
            CycleIndex = MonthlyIndex;
        }
        else if (cycle == BillingCycle.Quarterly)
        {
            CycleIndex = QuarterlyIndex;
        }
        else if (cycle == BillingCycle.Yearly)
        {
            CycleIndex = YearlyIndex;
        }
        else
        {
            CycleIndex = CustomIndex;
            int months = cycle.Unit == CycleUnit.Year ? cycle.Every * 12 : cycle.Every;
            UnitIndex = Math.Max(0, Array.IndexOf(customUnits, cycle.Unit == CycleUnit.Year ? CycleUnit.Month : cycle.Unit));
            EveryText = months.ToString(CultureInfo.CurrentCulture);
        }
    }

    private BillingCycle? SelectedCycle()
    {
        switch (CycleIndex)
        {
            case WeeklyIndex:
                return BillingCycle.Weekly;
            case QuarterlyIndex:
                return BillingCycle.Quarterly;
            case YearlyIndex:
                return BillingCycle.Yearly;
            case CustomIndex:
                CycleUnit unit = customUnits[Math.Clamp(UnitIndex, 0, customUnits.Length - 1)];

                if (!int.TryParse(EveryText.Trim(), NumberStyles.None, CultureInfo.CurrentCulture, out int every) || every < 1 || every > BillingCycle.MaximumEvery(unit))
                    return null;

                return new BillingCycle(unit, every);
            default:
                return BillingCycle.Monthly;
        }
    }

    private List<int> SelectedReminders()
    {
        List<int> reminders = [];

        if (RemindSevenDays)
            reminders.Add(7);

        if (RemindThreeDays)
            reminders.Add(3);

        if (RemindOneDay)
            reminders.Add(1);

        if (RemindSameDay)
            reminders.Add(0);

        return reminders;
    }

    private List<string> BuildVaultChoices(Guid? linked, IReadOnlyList<(Guid Id, string Title)>? vaultItems)
    {
        List<string> choices = [formatter.GetString(StringKeys.SubscriptionsVaultNone)];
        vaultIds.Add(null);

        if (vaultItems != null)
        {
            foreach ((Guid id, string title) in vaultItems)
            {
                choices.Add(title);
                vaultIds.Add(id);
            }
        }

        if (linked != null && !vaultIds.Contains(linked))
        {
            choices.Add(formatter.GetString(vaultItems == null ? StringKeys.SubscriptionsVaultLocked : StringKeys.SubscriptionsVaultMissing));
            vaultIds.Add(linked);
        }

        return choices;
    }

    private Subscription? Fail(string message)
    {
        ErrorText = message;
        return null;
    }

    private void UpdateCanSave()
    {
        CanSave = !HasPaymentError;
    }
    #endregion

    #region Partial Methods
    partial void OnCurrencyChanged(string value)
    {
        OnPropertyChanged(nameof(CurrencyIndex));
    }

    partial void OnCategoryChanged(string value)
    {
        OnPropertyChanged(nameof(CategoryIndex));
    }

    partial void OnPaymentMethodChanged(string value)
    {
        PaymentError = CardNumberGuard.LooksLikeCardNumber(value) ? formatter.GetString(StringKeys.SubscriptionsCardNumber) : string.Empty;
        OnPropertyChanged(nameof(HasPaymentError));
        UpdateCanSave();
    }

    partial void OnErrorTextChanged(string value)
    {
        OnPropertyChanged(nameof(HasError));
    }

    partial void OnCycleIndexChanged(int value)
    {
        IsCustomCycle = value == CustomIndex;
    }

    partial void OnStatusIndexChanged(int value)
    {
        IsTrial = value >= 0 && value < statuses.Length && statuses[value] == SubscriptionStatus.FreeTrial;

        if (IsTrial && TrialEnds == null)
            TrialEnds = NextDue;
    }
    #endregion

    #region Static Methods
    private static int IndexOf(IReadOnlyList<string> choices, string value, StringComparison comparison)
    {
        for (int index = 0; index < choices.Count; index++)
        {
            if (string.Equals(choices[index], value.Trim(), comparison))
                return index;
        }

        return -1;
    }

    /// <summary>
    /// Reads an amount typed in the user's own number format, or the invariant one.
    /// </summary>
    public static bool TryParseAmount(string value, out decimal amount)
    {
        string trimmed = value.Trim();

        if (decimal.TryParse(trimmed, NumberStyles.Number, CultureInfo.CurrentCulture, out amount) || decimal.TryParse(trimmed, NumberStyles.Number, CultureInfo.InvariantCulture, out amount))
            return amount >= 0 && amount <= SubscriptionRules.MaximumAmount;

        return false;
    }

    private static DateTimeOffset ToPicker(DateOnly date)
    {
        return new DateTimeOffset(date.ToDateTime(TimeOnly.MinValue));
    }

    private static string WithScheme(string address)
    {
        if (address.Length == 0 || address.Contains("://", StringComparison.Ordinal))
            return address;

        return SecureScheme + address;
    }
    #endregion
}
