using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace Bastion.Presentation.ViewModels;

/// <summary>
/// One Finding row: an item's name and path, why it is listed, its size and a button
/// that shows it in File Explorer. Rows never delete anything themselves.
///
/// A row for an item the clean plan offers carries its tick box: in Custom mode the person
/// ticks it, in Quick and Full the mode decides. A row with no plan item, such as a virtual
/// disk or a folder git tracks, has no tick box that can be changed.
/// </summary>
public sealed partial class FindingRowViewModel : ObservableObject
{
    #region Bindable Properties
    [ObservableProperty]
    public partial bool IsTicked { get; set; }

    /// <summary>
    /// True in Custom mode, when the tick box shows. It can be changed only when
    /// <see cref="CanTick"/> is true.
    /// </summary>
    [ObservableProperty]
    public partial bool ShowTick { get; set; }
    #endregion

    #region Properties
    public string Name { get; }

    public string Path { get; }

    public string Reason { get; }

    public string SizeText { get; }

    public long SizeOnDisk { get; }

    /// <summary>
    /// The plan item's path when the row can be ticked; null when it never can.
    /// </summary>
    public string? TickPath { get; private set; }

    public long FileCount { get; private set; }

    public bool CanTick
    {
        get
        {
            return TickPath != null;
        }
    }

    public IRelayCommand OpenFolderCommand { get; }
    #endregion

    #region Events
    public event EventHandler? TickChanged;
    #endregion

    public FindingRowViewModel(string name, string path, string reason, string sizeText, long sizeOnDisk, Action<string> openFolder)
    {
        Name = name;
        Path = path;
        Reason = reason;
        SizeText = sizeText;
        SizeOnDisk = sizeOnDisk;
        OpenFolderCommand = new RelayCommand(() => openFolder(path));
    }

    #region Public Methods
    /// <summary>
    /// Lets the row be ticked for the plan item at <paramref name="planPath"/>.
    /// </summary>
    public FindingRowViewModel Tickable(string planPath, long fileCount, bool ticked)
    {
        TickPath = planPath;
        FileCount = fileCount;
        IsTicked = ticked;
        return this;
    }
    #endregion

    #region Partial Methods
    partial void OnIsTickedChanged(bool value)
    {
        TickChanged?.Invoke(this, EventArgs.Empty);
    }
    #endregion
}
