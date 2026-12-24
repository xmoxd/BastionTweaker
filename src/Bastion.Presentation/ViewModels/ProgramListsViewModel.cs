using System.Collections.ObjectModel;
using Bastion.Presentation.Interfaces;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace Bastion.Presentation.ViewModels;

/// <summary>
/// The "Choose programs to hold back" dialog: the "Always hold back" and "Never hold back"
/// lists, edited here and kept only when the person presses Done.
/// </summary>
public sealed partial class ProgramListsViewModel : ObservableObject
{
    #region Fields
    private readonly IFolderPicker picker;
    #endregion

    #region Properties
    public ObservableCollection<ProgramRowViewModel> Always { get; } = [];

    public ObservableCollection<ProgramRowViewModel> Never { get; } = [];

    public bool IsAlwaysEmpty
    {
        get
        {
            return Always.Count == 0;
        }
    }

    public bool IsNeverEmpty
    {
        get
        {
            return Never.Count == 0;
        }
    }
    #endregion

    public ProgramListsViewModel(IReadOnlyList<string> always, IReadOnlyList<string> never, IFolderPicker picker)
    {
        this.picker = picker;

        foreach (string entry in always)
            Always.Add(new ProgramRowViewModel(entry, RemoveAlways));

        foreach (string entry in never)
            Never.Add(new ProgramRowViewModel(entry, RemoveNever));

        Always.CollectionChanged += (sender, e) => OnPropertyChanged(nameof(IsAlwaysEmpty));
        Never.CollectionChanged += (sender, e) => OnPropertyChanged(nameof(IsNeverEmpty));
    }

    #region Public Methods
    public IReadOnlyList<string> AlwaysEntries()
    {
        return Always.Select(row => row.Entry).ToList();
    }

    public IReadOnlyList<string> NeverEntries()
    {
        return Never.Select(row => row.Entry).ToList();
    }
    #endregion

    #region Private Methods
    /// <summary>
    /// A program goes on one list only: adding it to one takes it off the other.
    /// </summary>
    [RelayCommand]
    private async Task AddAlwaysAsync()
    {
        string? path = await picker.PickProgramAsync();

        if (path == null || Contains(Always, path))
            return;

        RemoveEntry(Never, path);
        Always.Add(new ProgramRowViewModel(path, RemoveAlways));
    }

    [RelayCommand]
    private async Task AddNeverAsync()
    {
        string? path = await picker.PickProgramAsync();

        if (path == null || Contains(Never, path))
            return;

        RemoveEntry(Always, path);
        Never.Add(new ProgramRowViewModel(path, RemoveNever));
    }

    private void RemoveAlways(ProgramRowViewModel row)
    {
        Always.Remove(row);
    }

    private void RemoveNever(ProgramRowViewModel row)
    {
        Never.Remove(row);
    }
    #endregion

    #region Static Methods
    private static bool Contains(ObservableCollection<ProgramRowViewModel> rows, string entry)
    {
        return rows.Any(row => string.Equals(row.Entry, entry, StringComparison.OrdinalIgnoreCase));
    }

    private static void RemoveEntry(ObservableCollection<ProgramRowViewModel> rows, string entry)
    {
        foreach (ProgramRowViewModel row in rows.Where(row => string.Equals(row.Entry, entry, StringComparison.OrdinalIgnoreCase)).ToList())
            rows.Remove(row);
    }
    #endregion
}
