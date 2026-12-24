using CommunityToolkit.Mvvm.Input;

namespace Bastion.Presentation.ViewModels;

/// <summary>
/// One folder in a Settings list. Folders Bastion adds by itself, such as its own
/// repository or the default build folders, carry a note and cannot be removed.
/// </summary>
public sealed partial class PathRowViewModel
{
    #region Constants
    private const string NoteSeparator = "  ";
    #endregion

    #region Fields
    private readonly Action<PathRowViewModel>? remove;
    #endregion

    #region Properties
    public string Path { get; }

    public string Note { get; }

    public string Text { get; }

    public bool CanRemove { get; }
    #endregion

    public PathRowViewModel(string path, string note, Action<PathRowViewModel>? remove)
    {
        Path = path;
        Note = note;
        this.remove = remove;
        CanRemove = remove != null;
        Text = note.Length == 0 ? path : string.Concat(path, NoteSeparator, note);
    }

    #region Private Methods
    [RelayCommand(CanExecute = nameof(CanRemove))]
    private void Remove()
    {
        remove?.Invoke(this);
    }
    #endregion
}
