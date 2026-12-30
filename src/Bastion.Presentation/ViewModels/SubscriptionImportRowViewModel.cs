using System.Globalization;
using Bastion.Core.Models;
using Bastion.Presentation.Constants;
using Bastion.Presentation.Services;
using CommunityToolkit.Mvvm.ComponentModel;

namespace Bastion.Presentation.ViewModels;

/// <summary>
/// One row in the import preview. A row is ready when it has an amount and a next due
/// date; one that came without them can have them filled in here, or be unticked. A row
/// with a mistake that filling in cannot fix, such as a bad currency, is never imported.
/// </summary>
public sealed partial class SubscriptionImportRowViewModel : ObservableObject
{
    #region Fields
    private readonly SubscriptionDraft draft;
    private readonly DisplayFormatter formatter;
    private readonly Action changed;
    private readonly bool isBuilt;
    #endregion

    #region Bindable Properties
    [ObservableProperty]
    public partial bool IsIncluded { get; set; }

    [ObservableProperty]
    public partial string AmountText { get; set; }

    [ObservableProperty]
    public partial DateTimeOffset? NextDue { get; set; }

    [ObservableProperty]
    public partial string Note { get; set; } = string.Empty;

    [ObservableProperty]
    public partial bool IsReady { get; set; }

    [ObservableProperty]
    public partial bool NeedsDetails { get; set; }
    #endregion

    #region Properties
    public string Name { get; }

    public string Currency { get; }

    public string Repeats { get; }

    public bool IsError
    {
        get
        {
            return draft.Problem != null;
        }
    }

    public bool IsEnabled
    {
        get
        {
            return draft.Problem == null;
        }
    }
    #endregion

    public SubscriptionImportRowViewModel(SubscriptionDraft draft, SubscriptionText text, DisplayFormatter formatter, Action changed)
    {
        this.draft = draft;
        this.formatter = formatter;
        this.changed = changed;
        Name = draft.Subscription.Name;
        Currency = draft.Subscription.Currency;
        Repeats = draft.Problem == null ? text.CycleLabel(draft.Subscription.Cycle) : string.Empty;
        AmountText = draft.NeedsAmount || draft.Problem != null ? string.Empty : draft.Subscription.Amount.ToString("0.00##", CultureInfo.CurrentCulture);
        NextDue = draft.NeedsNextDue || draft.Problem != null ? null : new DateTimeOffset(draft.Subscription.NextDue.ToDateTime(TimeOnly.MinValue));
        IsIncluded = draft.Problem == null;
        Update();
        isBuilt = true;
    }

    #region Public Methods
    /// <summary>
    /// The subscription with what was filled in, or null when the row is not ready.
    /// </summary>
    public Subscription? ToSubscription()
    {
        if (draft.Problem != null || NextDue == null || !SubscriptionEditorViewModel.TryParseAmount(AmountText, out decimal amount))
            return null;

        DateOnly due = DateOnly.FromDateTime(NextDue.Value.Date);
        return draft.Subscription with { Amount = amount, NextDue = due, AnchorDay = due.Day };
    }
    #endregion

    #region Private Methods
    private void Update()
    {
        if (draft.Problem != null)
        {
            IsReady = false;
            NeedsDetails = false;
            Note = formatter.Format(StringKeys.SubscriptionsImportRowProblem, draft.Line, draft.Problem);
            return;
        }

        bool hasAmount = SubscriptionEditorViewModel.TryParseAmount(AmountText, out _);
        bool hasDue = NextDue != null;
        IsReady = hasAmount && hasDue;
        NeedsDetails = !IsReady;

        if (IsReady)
            Note = formatter.GetString(StringKeys.SubscriptionsImportRowReady);
        else if (!hasAmount && !hasDue)
            Note = formatter.GetString(StringKeys.SubscriptionsImportRowNeedsBoth);
        else if (!hasAmount)
            Note = formatter.GetString(StringKeys.SubscriptionsImportRowNeedsAmount);
        else
            Note = formatter.GetString(StringKeys.SubscriptionsImportRowNeedsDue);
    }
    #endregion

    #region Partial Methods
    partial void OnIsIncludedChanged(bool value)
    {
        if (!isBuilt)
            return;

        changed();
    }

    partial void OnAmountTextChanged(string value)
    {
        if (!isBuilt)
            return;

        Update();
        changed();
    }

    partial void OnNextDueChanged(DateTimeOffset? value)
    {
        if (!isBuilt)
            return;

        Update();
        changed();
    }
    #endregion
}
