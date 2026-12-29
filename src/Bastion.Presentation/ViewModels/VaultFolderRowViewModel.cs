using System.Globalization;
using Bastion.Vault.Services;
using CommunityToolkit.Mvvm.ComponentModel;

namespace Bastion.Presentation.ViewModels;

/// <summary>
/// A folder in the vault list: a chevron, the folder's name and how many items it holds,
/// counting the folders inside it. Selecting the row opens or closes the folder.
/// Figma: Vault - Folders in the list.
/// </summary>
public sealed partial class VaultFolderRowViewModel : ObservableObject
{
    #region Constants
    private const string OpenGlyph = "\uE70D";
    private const string ClosedGlyph = "\uE76C";
    #endregion

    #region Bindable Properties
    [ObservableProperty]
    public partial bool IsOpen { get; set; }

    [ObservableProperty]
    public partial int Count { get; set; }

    [ObservableProperty]
    public partial string CountText { get; set; } = string.Empty;

    /// <summary>
    /// True while something dragged over the row can be dropped into the folder.
    /// Figma: Vault - Drag to a folder.
    /// </summary>
    [ObservableProperty]
    public partial bool IsDropTarget { get; set; }
    #endregion

    #region Properties
    public string Path { get; }

    public string Name { get; }

    /// <summary>
    /// How far the row is indented: 0 for a folder at the top of the list.
    /// </summary>
    public int Level { get; }

    public string ChevronGlyph
    {
        get
        {
            return IsOpen ? OpenGlyph : ClosedGlyph;
        }
    }
    #endregion

    public VaultFolderRowViewModel(string path)
    {
        Path = path;
        Name = VaultFolders.Name(path);
        Level = VaultFolders.Depth(path) - 1;
        CountText = Count.ToString(CultureInfo.CurrentCulture);
    }

    #region Partial Methods
    partial void OnIsOpenChanged(bool value)
    {
        OnPropertyChanged(nameof(ChevronGlyph));
    }

    partial void OnCountChanged(int value)
    {
        CountText = value.ToString(CultureInfo.CurrentCulture);
    }
    #endregion

    #region Override Methods
    /// <summary>
    /// The list reads the row's name from here, for screen readers and UI automation.
    /// </summary>
    public override string ToString()
    {
        return Name;
    }
    #endregion
}
