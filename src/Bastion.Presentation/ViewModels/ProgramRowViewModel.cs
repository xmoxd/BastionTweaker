using CommunityToolkit.Mvvm.Input;

namespace Bastion.Presentation.ViewModels;

/// <summary>
/// One program in a game session list, such as "Always hold back": its name, its full path
/// or file name, and Remove.
/// </summary>
public sealed class ProgramRowViewModel
{
    #region Properties
    public string Name { get; }

    /// <summary>
    /// What is kept in the settings: a full path, or a file name.
    /// </summary>
    public string Entry { get; }

    public IRelayCommand RemoveCommand { get; }
    #endregion

    public ProgramRowViewModel(string entry, Action<ProgramRowViewModel> remove)
    {
        Entry = entry;
        Name = NameOf(entry);
        RemoveCommand = new RelayCommand(() => remove(this));
    }

    #region Static Methods
    /// <summary>
    /// A program's name as people know it: its file name without ".exe".
    /// </summary>
    public static string NameOf(string entry)
    {
        return System.IO.Path.GetFileNameWithoutExtension(entry);
    }
    #endregion
}
