using System.Collections.ObjectModel;
using Bastion.Presentation.Constants;
using Bastion.Presentation.Enums;
using Bastion.Presentation.Interfaces;
using Bastion.Presentation.Services;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace Bastion.Presentation.ViewModels;

/// <summary>
/// Home's "Coming up" card: the monthly total of the active subscriptions, in the home
/// currency when every rate is known, then what is due soon and what expires soon. Subscriptions due within 7 days come from the
/// subscriptions page; vault items come with their titles only while the vault is open, and as
/// a count while it is locked, since the titles are encrypted.
/// </summary>
public sealed partial class PersonalSummaryViewModel : ObservableObject
{
    #region Constants
    private const int CautionDays = 7;
    #endregion

    #region Fields
    private readonly SubscriptionsViewModel subscriptions;
    private readonly VaultViewModel vault;
    private readonly INavigationService navigation;
    private readonly DisplayFormatter formatter;
    private readonly SubscriptionText text;
    private readonly TimeProvider timeProvider;
    #endregion

    #region Bindable Properties
    [ObservableProperty]
    public partial bool HasDueSoon { get; set; }

    [ObservableProperty]
    public partial bool HasExpiring { get; set; }

    [ObservableProperty]
    public partial string LockedExpiringText { get; set; } = string.Empty;

    [ObservableProperty]
    public partial string MonthlyTotalText { get; set; } = string.Empty;

    [ObservableProperty]
    public partial string MonthlyTotalDetail { get; set; } = string.Empty;

    [ObservableProperty]
    public partial bool HasSubscriptions { get; set; }
    #endregion

    #region Properties
    public ObservableCollection<HomeReminderRowViewModel> DueSoon { get; } = [];

    public ObservableCollection<HomeReminderRowViewModel> ExpiringSoon { get; } = [];

    public bool HasLockedExpiring
    {
        get
        {
            return LockedExpiringText.Length > 0;
        }
    }

    public bool HasAnyCard
    {
        get
        {
            return HasDueSoon || HasExpiring;
        }
    }

    /// <summary>
    /// The card shows while there is a subscription or something due or expiring.
    /// </summary>
    public bool HasComingUp
    {
        get
        {
            return HasSubscriptions || HasAnyCard;
        }
    }

    public bool HasNothingDue
    {
        get
        {
            return HasSubscriptions && !HasDueSoon;
        }
    }
    #endregion

    public PersonalSummaryViewModel(SubscriptionsViewModel subscriptions, VaultViewModel vault, INavigationService navigation, ILocalizedStrings strings, TimeProvider timeProvider)
    {
        this.subscriptions = subscriptions;
        this.vault = vault;
        this.navigation = navigation;
        this.timeProvider = timeProvider;
        formatter = new DisplayFormatter(strings);
        text = new SubscriptionText(formatter);
    }

    #region Public Methods
    public async Task RefreshAsync()
    {
        DueSoon.Clear();

        foreach ((Guid _, string title, string when, bool isTrial) in await subscriptions.DueSoonAsync())
            DueSoon.Add(new HomeReminderRowViewModel(title, when, isTrial ? ReminderTone.Caution : ReminderTone.Plain));

        HasDueSoon = DueSoon.Count > 0;
        int active = subscriptions.ActiveCount;
        HasSubscriptions = active > 0;
        MonthlyTotalText = HasSubscriptions ? subscriptions.MonthlyText : string.Empty;
        MonthlyTotalDetail = HasSubscriptions ? formatter.FormatCount(active, StringKeys.HomeMonthlyForOne, StringKeys.HomeMonthlyFor) : string.Empty;
        ExpiringSoon.Clear();
        (IReadOnlyList<(string Title, DateTimeOffset ExpiresAt)> items, int count) = vault.ExpiringSoon();
        DateTimeOffset now = timeProvider.GetUtcNow();

        foreach ((string title, DateTimeOffset expiresAt) in items)
            ExpiringSoon.Add(Row(title, expiresAt, now));

        LockedExpiringText = items.Count == 0 && count > 0 ? formatter.FormatPlural(count, StringKeys.HomeVaultLockedExpiringOne, StringKeys.HomeVaultLockedExpiring, count) : string.Empty;
        HasExpiring = ExpiringSoon.Count > 0 || count > 0;
        OnPropertyChanged(nameof(HasAnyCard));
        OnPropertyChanged(nameof(HasComingUp));
        OnPropertyChanged(nameof(HasNothingDue));
    }
    #endregion

    #region Private Methods
    [RelayCommand]
    private void OpenSubscriptions()
    {
        navigation.NavigateTo(AppPage.Subscriptions, null);
    }

    [RelayCommand]
    private void OpenVault()
    {
        navigation.NavigateTo(AppPage.Vault, null);
    }

    private HomeReminderRowViewModel Row(string title, DateTimeOffset expiresAt, DateTimeOffset now)
    {
        if (expiresAt <= now)
            return new HomeReminderRowViewModel(title, formatter.GetString(StringKeys.HomeVaultExpired), ReminderTone.Critical);

        DateOnly today = DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(now, timeProvider.LocalTimeZone).DateTime);
        DateOnly day = DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(expiresAt, timeProvider.LocalTimeZone).DateTime);
        int days = day.DayNumber - today.DayNumber;
        return new HomeReminderRowViewModel(title, text.InDays(days), days <= CautionDays ? ReminderTone.Caution : ReminderTone.Plain);
    }
    #endregion

    #region Partial Methods
    partial void OnLockedExpiringTextChanged(string value)
    {
        OnPropertyChanged(nameof(HasLockedExpiring));
    }

    partial void OnHasDueSoonChanged(bool value)
    {
        OnPropertyChanged(nameof(HasAnyCard));
        OnPropertyChanged(nameof(HasComingUp));
        OnPropertyChanged(nameof(HasNothingDue));
    }

    partial void OnHasSubscriptionsChanged(bool value)
    {
        OnPropertyChanged(nameof(HasComingUp));
        OnPropertyChanged(nameof(HasNothingDue));
    }

    partial void OnHasExpiringChanged(bool value)
    {
        OnPropertyChanged(nameof(HasAnyCard));
        OnPropertyChanged(nameof(HasComingUp));
    }
    #endregion
}
