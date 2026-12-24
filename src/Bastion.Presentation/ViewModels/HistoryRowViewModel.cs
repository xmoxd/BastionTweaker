using Bastion.Core.Models;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace Bastion.Presentation.ViewModels;

/// <summary>
/// One change in History: what was changed, when, and either Undo or why it can't be
/// undone.
/// </summary>
public sealed partial class HistoryRowViewModel : ObservableObject
{
    #region Fields
    private readonly Func<HistoryRowViewModel, Task> undo;
    #endregion

    #region Bindable Properties
    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(UndoCommand))]
    public partial bool IsBusy { get; set; }
    #endregion

    #region Properties
    public HistoryEntry Entry { get; }

    public string Glyph { get; }

    public string Title { get; }

    public string DetailText { get; }

    public string TimeText { get; }

    public bool CanUndo { get; }

    public string StateText { get; }

    public bool HasStateText
    {
        get
        {
            return !CanUndo;
        }
    }
    #endregion

    public HistoryRowViewModel(HistoryEntry entry, string glyph, string title, string detailText, string timeText, bool canUndo, string stateText, Func<HistoryRowViewModel, Task> undo)
    {
        Entry = entry;
        Glyph = glyph;
        Title = title;
        DetailText = detailText;
        TimeText = timeText;
        CanUndo = canUndo;
        StateText = stateText;
        this.undo = undo;
    }

    #region Private Methods
    [RelayCommand(CanExecute = nameof(CanRunUndo))]
    private Task UndoAsync()
    {
        return undo(this);
    }

    private bool CanRunUndo()
    {
        return CanUndo && !IsBusy;
    }
    #endregion
}
