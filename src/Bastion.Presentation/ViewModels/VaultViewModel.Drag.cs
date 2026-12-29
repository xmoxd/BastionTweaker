using Bastion.Presentation.Constants;
using Bastion.Vault.Services;

namespace Bastion.Presentation.ViewModels;

/// <summary>
/// Dragging an item or a folder onto a folder in the vault list, or onto the empty space
/// below the rows to move it to the top of the list. A drop does what Move to… does, with
/// the same checks and the same History entry. Figma: Vault - Drag to a folder.
/// </summary>
public sealed partial class VaultViewModel
{
    #region Public Methods
    /// <summary>
    /// The folder a drop on <paramref name="target"/> lands in: a folder row's own folder, or
    /// the top of the list (an empty path) for the empty space, given as null. An item row
    /// takes no drop, so it gives null.
    /// </summary>
    public static string? DropFolder(object? target)
    {
        if (target == null)
            return string.Empty;

        if (target is VaultFolderRowViewModel folder)
            return folder.Path;

        return null;
    }

    /// <summary>
    /// Whether <paramref name="dragged"/> may be dropped into <paramref name="folder"/>: not
    /// where it already is, and never a folder into itself or one of its own folders.
    /// </summary>
    public bool CanDrop(object? dragged, string? folder)
    {
        if (store.Session == null || folder == null)
            return false;

        if (dragged is VaultItemRowViewModel item)
            return !VaultFolders.Comparer.Equals(item.Folder, folder);

        if (dragged is VaultFolderRowViewModel source)
            return !VaultFolders.IsInside(folder, source.Path) && !VaultFolders.Comparer.Equals(VaultFolders.Parent(source.Path), folder);

        return false;
    }

    /// <summary>
    /// The words beside the pointer while dragging over <paramref name="folder"/>.
    /// </summary>
    public string DropCaption(string folder)
    {
        if (folder.Length == 0)
            return Text(StringKeys.VaultDropToTop);

        return formatter.Format(StringKeys.VaultDropTo, VaultFolders.Name(folder));
    }

    /// <summary>
    /// Moves what was dragged into <paramref name="folder"/>, when it may go there.
    /// </summary>
    public async Task DropAsync(object? dragged, string? folder)
    {
        if (!CanDrop(dragged, folder) || folder == null)
            return;

        if (dragged is VaultItemRowViewModel item)
        {
            await MoveItemsAsync([item.Id], folder);
        }
        else if (dragged is VaultFolderRowViewModel source)
        {
            await MoveFolderAsync(source.Path, folder);
        }
    }
    #endregion
}
