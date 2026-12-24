using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace Bastion.Presentation.ViewModels;

/// <summary>
/// One Category group: an expander with the group's icon, name, count and size, showing
/// its largest rows first and the rest after "Show all". A paged group, such as the items a
/// clean skipped, shows a page of rows at a time and the next page after "Show more", so
/// hundreds of rows are never built at once.
/// </summary>
public sealed partial class CategoryGroupViewModel : ObservableObject
{
    #region Constants
    public const int FirstRowCount = 3;
    public const int PageRowCount = 50;
    #endregion

    #region Fields
    private readonly IReadOnlyList<FindingRowViewModel> allRows;
    private readonly int pageSize;
    private bool updating;
    #endregion

    #region Bindable Properties
    [ObservableProperty]
    public partial bool IsExpanded { get; set; }

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(ShowAllCommand))]
    public partial bool CanShowAll { get; set; }

    /// <summary>
    /// True in Custom mode, when every group and row shows its tick box. One that can never
    /// be ticked shows it turned off.
    /// </summary>
    [ObservableProperty]
    public partial bool ShowTick { get; set; }

    [ObservableProperty]
    public partial string CountText { get; set; }
    #endregion

    #region Properties
    public string Glyph { get; }

    public string Name { get; }

    public string SizeText { get; }

    public long SizeOnDisk { get; }

    public string ShowAllText { get; }

    public ObservableCollection<FindingRowViewModel> Rows { get; }

    /// <summary>
    /// The machines, for the Virtual machines group, which lists them in place of rows.
    /// </summary>
    public IReadOnlyList<VirtualMachineViewModel> Machines { get; init; } = [];

    public bool HasMachines
    {
        get
        {
            return Machines.Count > 0;
        }
    }

    /// <summary>
    /// A note shown above the group's contents, with an optional button beside it.
    /// </summary>
    public string NoteText { get; init; } = string.Empty;

    public bool HasNote
    {
        get
        {
            return NoteText.Length > 0;
        }
    }

    public string NoteActionText { get; init; } = string.Empty;

    public IRelayCommand? NoteActionCommand { get; init; }

    public bool HasNoteAction
    {
        get
        {
            return NoteActionCommand != null;
        }
    }

    public IReadOnlyList<FindingRowViewModel> AllRows
    {
        get
        {
            return allRows;
        }
    }

    public bool CanTick
    {
        get
        {
            return allRows.Any(row => row.CanTick);
        }
    }

    /// <summary>
    /// Ticked when every row that can be ticked is, unticked when none is, and in between
    /// otherwise. Setting it ticks or unticks every row that can be. The tick box's two-way
    /// binding writes back each value it is shown, "in between" included, so a value that
    /// is in between or already shown changes nothing.
    /// </summary>
    public bool? IsTicked
    {
        get
        {
            List<FindingRowViewModel> tickable = allRows.Where(row => row.CanTick).ToList();
            if (tickable.Count == 0 || tickable.All(row => !row.IsTicked))
                return false;
            return tickable.All(row => row.IsTicked) ? true : null;
        }
        set
        {
            if (value == null || value == IsTicked)
                return;

            bool ticked = value.Value;
            updating = true;
            foreach (FindingRowViewModel row in allRows.Where(row => row.CanTick))
                row.IsTicked = ticked;
            updating = false;
            OnPropertyChanged();
            SelectionChanged?.Invoke(this, EventArgs.Empty);
        }
    }

    public bool IsTickEnabled
    {
        get
        {
            return ShowTick && CanTick;
        }
    }
    #endregion

    #region Events
    /// <summary>
    /// Raised when a row's tick changes.
    /// </summary>
    public event EventHandler? SelectionChanged;
    #endregion

    public CategoryGroupViewModel(string glyph, string name, string countText, string sizeText, long sizeOnDisk, string showAllText, IReadOnlyList<FindingRowViewModel> rows) : this(glyph, name, countText, sizeText, sizeOnDisk, showAllText, rows, FirstRowCount, false)
    {
    }

    private CategoryGroupViewModel(string glyph, string name, string countText, string sizeText, long sizeOnDisk, string showAllText, IReadOnlyList<FindingRowViewModel> rows, int firstCount, bool paged)
    {
        pageSize = paged ? firstCount : 0;
        Glyph = glyph;
        Name = name;
        CountText = countText;
        SizeText = sizeText;
        SizeOnDisk = sizeOnDisk;
        ShowAllText = showAllText;
        allRows = rows;
        Rows = new ObservableCollection<FindingRowViewModel>(rows.Take(firstCount));
        CanShowAll = rows.Count > firstCount;

        foreach (FindingRowViewModel row in rows)
            row.TickChanged += OnRowTickChanged;
    }

    #region Private Methods
    [RelayCommand(CanExecute = nameof(CanShowAll))]
    private void ShowAll()
    {
        IEnumerable<FindingRowViewModel> next = allRows.Skip(Rows.Count);

        if (pageSize > 0)
            next = next.Take(pageSize);

        foreach (FindingRowViewModel row in next.ToList())
            Rows.Add(row);

        CanShowAll = Rows.Count < allRows.Count;
    }
    #endregion

    #region Partial Methods
    partial void OnShowTickChanged(bool value)
    {
        foreach (FindingRowViewModel row in allRows)
            row.ShowTick = value;
        OnPropertyChanged(nameof(IsTickEnabled));
    }
    #endregion

    #region Event Handlers
    private void OnRowTickChanged(object? sender, EventArgs e)
    {
        if (updating)
            return;
        OnPropertyChanged(nameof(IsTicked));
        SelectionChanged?.Invoke(this, EventArgs.Empty);
    }
    #endregion

    #region Static Methods
    /// <summary>
    /// A collapsed group that shows <see cref="PageRowCount"/> rows when opened and the next
    /// page each time "Show more" is pressed.
    /// </summary>
    public static CategoryGroupViewModel CreatePaged(string glyph, string name, string countText, string sizeText, long sizeOnDisk, string showMoreText, IReadOnlyList<FindingRowViewModel> rows)
    {
        return new CategoryGroupViewModel(glyph, name, countText, sizeText, sizeOnDisk, showMoreText, rows, PageRowCount, true);
    }
    #endregion
}
