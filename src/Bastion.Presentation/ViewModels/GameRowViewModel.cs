using CommunityToolkit.Mvvm.Input;

namespace Bastion.Presentation.ViewModels;

/// <summary>
/// One game Bastion recognises: its name, where it was found, and Remove for one the person
/// added.
/// </summary>
public sealed class GameRowViewModel
{
    #region Properties
    public string Name { get; }

    public string Detail { get; }

    public string Path { get; }

    public bool IsAddedByUser { get; }

    public bool IsFoundAutomatically
    {
        get
        {
            return !IsAddedByUser;
        }
    }

    public IRelayCommand RemoveCommand { get; }
    #endregion

    public GameRowViewModel(string name, string detail, string path, bool isAddedByUser, Action<GameRowViewModel> remove)
    {
        Name = name;
        Detail = detail;
        Path = path;
        IsAddedByUser = isAddedByUser;
        RemoveCommand = new RelayCommand(() => remove(this));
    }
}
