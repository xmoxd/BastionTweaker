using Bastion.Core.Models;
using CommunityToolkit.Mvvm.Input;

namespace Bastion.Presentation.ViewModels;

/// <summary>
/// One row in Large files: name and folder, type, size and when it was last changed, with
/// "Open folder" and a menu that moves it to the Recycle Bin or to another drive.
/// </summary>
public sealed class LargeFileRowViewModel
{
    #region Constants
    private const string FolderGlyph = "\uE8B7";
    private const string FileGlyph = "\uE8A5";
    #endregion

    #region Properties
    public LargeFileItem Item { get; }

    public string Name { get; }

    public string Folder { get; }

    public string TypeText { get; }

    public string SizeText { get; }

    public string LastUsedText { get; }

    public string Glyph
    {
        get
        {
            return Item.IsFolder ? FolderGlyph : FileGlyph;
        }
    }

    public IRelayCommand OpenFolderCommand { get; }

    public IAsyncRelayCommand RecycleCommand { get; }

    public IAsyncRelayCommand MoveCommand { get; }
    #endregion

    public LargeFileRowViewModel(LargeFileItem item, string typeText, string sizeText, string lastUsedText, Action<LargeFileRowViewModel> openFolder, Func<LargeFileRowViewModel, Task> recycle, Func<LargeFileRowViewModel, Task> move)
    {
        Item = item;
        string trimmed = Path.TrimEndingDirectorySeparator(item.Path);
        Name = Path.GetFileName(trimmed);
        Folder = Path.GetDirectoryName(trimmed) ?? string.Empty;
        TypeText = typeText;
        SizeText = sizeText;
        LastUsedText = lastUsedText;
        OpenFolderCommand = new RelayCommand(() => openFolder(this));
        RecycleCommand = new AsyncRelayCommand(() => recycle(this));
        MoveCommand = new AsyncRelayCommand(() => move(this));
    }
}
