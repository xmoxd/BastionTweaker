using System.Collections.ObjectModel;
using Bastion.Core.Models;
using Bastion.Presentation.Constants;
using Bastion.Presentation.Services;
using CommunityToolkit.Mvvm.ComponentModel;

namespace Bastion.Presentation.ViewModels;

/// <summary>
/// The import dialog: rows from a CSV file or pasted from a spreadsheet, each shown before
/// anything is added. The import button is enabled once every ticked row is ready, and it
/// says how many will be added.
///
/// Figma: Subscriptions - Import preview.
/// </summary>
public sealed partial class SubscriptionImportViewModel : ObservableObject
{
    #region Fields
    private readonly DisplayFormatter formatter;
    private readonly SubscriptionText text;
    private string source = string.Empty;
    #endregion

    #region Bindable Properties
    [ObservableProperty]
    public partial bool HasRows { get; set; }

    [ObservableProperty]
    public partial string Summary { get; set; } = string.Empty;

    [ObservableProperty]
    public partial string Hint { get; set; } = string.Empty;

    [ObservableProperty]
    public partial string ImportText { get; set; } = string.Empty;

    [ObservableProperty]
    public partial bool CanImport { get; set; }

    [ObservableProperty]
    public partial string Error { get; set; } = string.Empty;

    [ObservableProperty]
    public partial bool HasError { get; set; }

    [ObservableProperty]
    public partial string Message { get; set; } = string.Empty;

    [ObservableProperty]
    public partial bool HasMessage { get; set; }
    #endregion

    #region Properties
    public ObservableCollection<SubscriptionImportRowViewModel> Rows { get; } = [];

    /// <summary>
    /// The file name, or "the pasted rows", that the rows came from.
    /// </summary>
    public string Source
    {
        get
        {
            return source;
        }
    }
    #endregion

    public SubscriptionImportViewModel(DisplayFormatter formatter, SubscriptionText text)
    {
        this.formatter = formatter;
        this.text = text;
        Clear();
    }

    #region Public Methods
    public void Clear()
    {
        source = string.Empty;
        Rows.Clear();
        ShowError(string.Empty);
        ShowMessage(string.Empty);
        Refresh();
    }

    /// <summary>
    /// Shows what was read from <paramref name="from"/>, in place of any earlier rows.
    /// </summary>
    public void Load(CsvDraftResult result, string from)
    {
        Rows.Clear();
        ShowMessage(string.Empty);

        if (result.Problem != null)
        {
            source = string.Empty;
            ShowError(formatter.Format(StringKeys.SubscriptionsImportFailed, from, result.Problem));
            Refresh();
            return;
        }

        source = from;
        ShowError(string.Empty);

        foreach (SubscriptionDraft draft in result.Drafts)
            Rows.Add(new SubscriptionImportRowViewModel(draft, text, formatter, Refresh));

        Refresh();
    }

    public void ShowError(string error)
    {
        Error = error;
        HasError = error.Length > 0;
    }

    public void ShowMessage(string message)
    {
        Message = message;
        HasMessage = message.Length > 0;
    }

    /// <summary>
    /// The ticked rows that are ready, with what was filled in.
    /// </summary>
    public List<Subscription> ReadySubscriptions()
    {
        return [.. Rows.Where(row => row.IsIncluded).Select(row => row.ToSubscription()).OfType<Subscription>()];
    }
    #endregion

    #region Private Methods
    private void Refresh()
    {
        HasRows = Rows.Count > 0;
        int ready = Rows.Count(row => row.IsReady);
        int unreadable = Rows.Count(row => row.IsError);
        int needing = Rows.Count - ready - unreadable;
        int importing = Rows.Count(row => row.IsIncluded && row.IsReady);
        int waiting = Rows.Count(row => row.IsIncluded && row.NeedsDetails);

        List<string> parts = [];

        if (ready > 0)
            parts.Add(formatter.Format(StringKeys.SubscriptionsImportReady, ready));

        if (needing > 0)
            parts.Add(formatter.FormatPlural(needing, StringKeys.SubscriptionsImportNeedsOne, StringKeys.SubscriptionsImportNeeds, needing));

        if (unreadable > 0)
            parts.Add(formatter.Format(StringKeys.SubscriptionsImportUnreadable, unreadable));

        string rows = formatter.FormatCount(Rows.Count, StringKeys.SubscriptionsImportRowsOne, StringKeys.SubscriptionsImportRows);
        Summary = HasRows ? formatter.Format(StringKeys.SubscriptionsImportRead, source, rows, text.JoinAnd(parts)) : string.Empty;

        string keeps = formatter.GetString(StringKeys.SubscriptionsImportKeeps);
        Hint = waiting > 0 ? formatter.FormatPlural(waiting, StringKeys.SubscriptionsImportFillOne, StringKeys.SubscriptionsImportFill, waiting) + " " + keeps : keeps;

        CanImport = importing > 0 && waiting == 0;
        ImportText = importing > 0 ? formatter.Format(StringKeys.SubscriptionsImportButton, formatter.FormatCount(importing, StringKeys.SubscriptionsCountOne, StringKeys.SubscriptionsCount)) : formatter.GetString(StringKeys.SubscriptionsImportButtonNone);
    }
    #endregion
}
