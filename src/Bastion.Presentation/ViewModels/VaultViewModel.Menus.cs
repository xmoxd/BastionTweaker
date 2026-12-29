using Bastion.Core.Enums;
using Bastion.Presentation.Constants;
using Bastion.Presentation.Enums;
using Bastion.Presentation.Models;
using Bastion.Presentation.Services;
using Bastion.Vault.Enums;
using Bastion.Vault.Format;
using Bastion.Vault.Model;
using Bastion.Vault.Services;

namespace Bastion.Presentation.ViewModels;

/// <summary>
/// The right-click menus of the vault list: one for a folder, one for an item and one for
/// the empty space below them, and what their commands do.
/// Figma: Folder right-click menu, Item right-click menu, List right-click menu.
/// </summary>
public sealed partial class VaultViewModel
{
    #region Constants
    private const string NewGlyph = "\uE710";
    private const string NewFolderGlyph = "\uE8F4";
    private const string RenameGlyph = "\uE8AC";
    private const string MoveGlyph = "\uE8DE";
    private const string ExpandGlyph = "\uE70D";
    private const string CollapseGlyph = "\uE70E";
    private const string DeleteGlyph = "\uE74D";
    private const string UsernameGlyph = "\uE77B";
    private const string PasswordGlyph = "\uE8C8";
    private const string WebsiteGlyph = "\uE774";
    private const string EditGlyph = "\uE70F";
    private const string DuplicateGlyph = "\uE16F";
    private const string FavouriteGlyph = "\uE734";
    private const string FolderGlyph = "\uE8D5";
    private const string SortGlyph = "\uE8CB";
    #endregion

    #region Static Fields
    private static readonly (VaultItemType Type, string Glyph)[] newItemTypes = [(VaultItemType.Password, "\uE8D7"), (VaultItemType.AccessToken, "\uE943"), (VaultItemType.Certificate, "\uEB95"), (VaultItemType.SecureNote, "\uE70B"), (VaultItemType.File, "\uE8A5")];
    #endregion

    #region Fields
    private VaultSortOrder sortOrder = VaultSortOrder.Name;
    private readonly List<Guid> moveIntoNewFolder = [];
    #endregion

    #region Events
    /// <summary>
    /// Raised when a menu command needs the New folder or Rename folder dialog. The dialog's
    /// fields are filled before this is raised.
    /// </summary>
    public event EventHandler? FolderDialogRequested;
    #endregion

    #region Properties
    public VaultSortOrder SortOrder
    {
        get
        {
            return sortOrder;
        }
    }
    #endregion

    #region Public Methods
    /// <summary>
    /// The menu for a folder in the list.
    /// </summary>
    public IReadOnlyList<VaultMenuEntry> FolderMenu(VaultFolderRowViewModel row)
    {
        string path = row.Path;

        return
        [
            VaultMenuEntry.Submenu(Text(StringKeys.VaultMenuNewItemHere), NewGlyph, NewItemEntries(path)),
            VaultMenuEntry.Command(Text(StringKeys.VaultMenuNewFolderInside), NewFolderGlyph, () => RequestNewFolder(path, []), Text(StringKeys.VaultKeyNewFolder), shortcut: VaultMenuShortcut.NewFolder),
            VaultMenuEntry.Separator(),
            VaultMenuEntry.Command(Text(StringKeys.VaultMenuRename), RenameGlyph, () => RequestRenameFolder(path), Text(StringKeys.VaultKeyRename), shortcut: VaultMenuShortcut.Rename),
            VaultMenuEntry.Submenu(Text(StringKeys.VaultMenuMoveTo), MoveGlyph, FolderDestinations(path)),
            VaultMenuEntry.Separator(),
            VaultMenuEntry.Command(Text(StringKeys.VaultMenuExpandInside), ExpandGlyph, () => SetFoldersOpen(path, true)),
            VaultMenuEntry.Command(Text(StringKeys.VaultMenuCollapseInside), CollapseGlyph, () => SetFoldersOpen(path, false)),
            VaultMenuEntry.Separator(),
            VaultMenuEntry.Command(Text(StringKeys.VaultMenuDeleteFolder), DeleteGlyph, () => DeleteFolderAsync(path), Text(StringKeys.VaultKeyDelete), shortcut: VaultMenuShortcut.Delete)
        ];
    }

    /// <summary>
    /// The menu for an item in the list. Right-clicking an item opens it, so the commands
    /// that work on the open item work on this one.
    /// </summary>
    public IReadOnlyList<VaultMenuEntry> ItemMenu(VaultItemRowViewModel row)
    {
        List<VaultMenuEntry> entries = [];
        Guid id = row.Id;

        switch (row.Entry.Type)
        {
            case VaultItemType.Password:
                if (row.Entry.Subtitle.Length > 0)
                    entries.Add(VaultMenuEntry.Command(Text(StringKeys.VaultMenuCopyUsername), UsernameGlyph, () => CopyFieldAsync(id, VaultFieldNames.Username)));

                entries.Add(VaultMenuEntry.Command(Text(StringKeys.VaultMenuCopyPassword), PasswordGlyph, () => CopyFieldAsync(id, VaultFieldNames.Password), Text(StringKeys.VaultKeyCopySecret), shortcut: VaultMenuShortcut.CopySecret));
                entries.Add(VaultMenuEntry.Command(Text(StringKeys.VaultMenuOpenWebsite), WebsiteGlyph, () => OpenWebsiteAsync(id)));
                entries.Add(VaultMenuEntry.Separator());
                break;
            case VaultItemType.AccessToken:
                entries.Add(VaultMenuEntry.Command(Text(StringKeys.VaultMenuCopyToken), PasswordGlyph, () => CopyFieldAsync(id, VaultFieldNames.Token), Text(StringKeys.VaultKeyCopySecret), shortcut: VaultMenuShortcut.CopySecret));
                entries.Add(VaultMenuEntry.Separator());
                break;
        }

        entries.Add(VaultMenuEntry.Command(Text(StringKeys.VaultMenuEdit), EditGlyph, () => OnSelected(row, EditSelectedCommand.Execute), Text(StringKeys.VaultKeyEdit), shortcut: VaultMenuShortcut.Edit));
        entries.Add(VaultMenuEntry.Command(Text(StringKeys.VaultMenuDuplicate), DuplicateGlyph, () => DuplicateAsync(id)));
        entries.Add(VaultMenuEntry.Submenu(Text(StringKeys.VaultMenuMoveToFolder), MoveGlyph, ItemDestinations(row)));
        entries.Add(VaultMenuEntry.Command(Text(row.Entry.Favourite ? StringKeys.VaultMenuRemoveFavourite : StringKeys.VaultMenuAddFavourite), FavouriteGlyph, () => OnSelectedAsync(row, ToggleFavouriteCommand.ExecuteAsync)));
        entries.Add(VaultMenuEntry.Separator());
        entries.Add(VaultMenuEntry.Command(Text(StringKeys.VaultMenuDelete), DeleteGlyph, () => OnSelectedAsync(row, DeleteSelectedCommand.ExecuteAsync), Text(StringKeys.VaultKeyDelete), shortcut: VaultMenuShortcut.Delete));
        return entries;
    }

    /// <summary>
    /// The menu for the empty space in the list.
    /// </summary>
    public IReadOnlyList<VaultMenuEntry> ListMenu()
    {
        List<VaultMenuEntry> sorts = [];

        foreach ((VaultSortOrder order, string key) in new[] { (VaultSortOrder.Name, StringKeys.VaultSortName), (VaultSortOrder.LastChanged, StringKeys.VaultSortLastChanged), (VaultSortOrder.Type, StringKeys.VaultSortType) })
            sorts.Add(VaultMenuEntry.Command(Text(key), string.Empty, () => SortBy(order), isChecked: order == sortOrder));

        return
        [
            VaultMenuEntry.Command(Text(StringKeys.VaultMenuNewFolder), NewFolderGlyph, () => RequestNewFolder(string.Empty, []), Text(StringKeys.VaultKeyNewFolder), shortcut: VaultMenuShortcut.NewFolder),
            VaultMenuEntry.Submenu(Text(StringKeys.VaultMenuNewItem), NewGlyph, NewItemEntries(string.Empty)),
            VaultMenuEntry.Separator(),
            VaultMenuEntry.Command(Text(StringKeys.VaultMenuExpandAll), ExpandGlyph, () => SetFoldersOpen(string.Empty, true)),
            VaultMenuEntry.Command(Text(StringKeys.VaultMenuCollapseAll), CollapseGlyph, () => SetFoldersOpen(string.Empty, false)),
            VaultMenuEntry.Separator(),
            VaultMenuEntry.Submenu(Text(StringKeys.VaultMenuSortBy), SortGlyph, sorts)
        ];
    }

    /// <summary>
    /// The command a keyboard shortcut runs for a row in the list, or for the list itself
    /// when <paramref name="row"/> is null. Null when the shortcut does nothing there.
    /// </summary>
    public VaultMenuEntry? ShortcutCommand(object? row, VaultMenuShortcut shortcut)
    {
        IReadOnlyList<VaultMenuEntry> menu = row switch
        {
            VaultFolderRowViewModel folder => FolderMenu(folder),
            VaultItemRowViewModel item => ItemMenu(item),
            _ => ListMenu()
        };
        VaultMenuEntry? found = menu.FirstOrDefault(entry => entry.Shortcut == shortcut && entry.IsEnabled);

        if (found == null && shortcut == VaultMenuShortcut.NewFolder && row is VaultItemRowViewModel)
            found = ListMenu().FirstOrDefault(entry => entry.Shortcut == shortcut);

        return found;
    }

    /// <summary>
    /// Opens or closes every folder inside <paramref name="path"/>, and the folder itself.
    /// An empty path means every folder in the vault.
    /// </summary>
    public void SetFoldersOpen(string path, bool open)
    {
        if (store.Session == null)
            return;

        HashSet<string> closed = IsFiltering() ? closedWhileFiltering : closedFolders;

        foreach (string folder in store.Session.Folders.Where(folder => path.Length == 0 || VaultFolders.IsInside(folder, path)))
        {
            if (open)
            {
                closed.Remove(folder);
            }
            else
            {
                closed.Add(folder);
            }
        }

        ApplyFilter();
    }

    public void SortBy(VaultSortOrder order)
    {
        if (sortOrder == order)
            return;

        sortOrder = order;
        OnPropertyChanged(nameof(SortOrder));
        ApplyFilter();
    }

    /// <summary>
    /// Moves a folder, with everything in it, into another folder or to the top of the list.
    /// </summary>
    public async Task MoveFolderAsync(string path, string newParent)
    {
        if (store.Session == null)
            return;

        string name = VaultFolders.Name(path);
        string target = VaultFolders.Join(newParent, name);

        if (VaultFolders.Comparer.Equals(path, target))
            return;

        if (store.Session.Folders.Any(folder => VaultFolders.Comparer.Equals(folder, target)))
        {
            ShowNoticeText(Text(StringKeys.VaultCouldNotMoveTitle), formatter.Format(StringKeys.VaultFolderNameTaken, name));
            return;
        }

        int deepest = store.Session.Folders.Where(folder => VaultFolders.IsInside(folder, path)).Select(VaultFolders.Depth).DefaultIfEmpty(VaultFolders.Depth(path)).Max() - VaultFolders.Depth(path) + VaultFolders.Depth(target);

        if (deepest > VaultFolders.MaximumDepth)
        {
            ShowNoticeText(Text(StringKeys.VaultCouldNotMoveTitle), formatter.Format(StringKeys.VaultFolderTooDeep, VaultFolders.MaximumDepth));
            return;
        }

        try
        {
            string moved = await Task.Run(() => store.MoveFolder(path, newParent));
            RebaseClosedFolders(path, moved);
            OpenFoldersHolding(newParent);
            Record(PersonalAction.Moved, name);
        }
        catch (Exception exception) when (exception is ArgumentException or InvalidOperationException or KeyNotFoundException or IOException or UnauthorizedAccessException or VaultFormatException)
        {
            ShowNoticeText(Text(StringKeys.VaultCouldNotMoveTitle), formatter.Format(StringKeys.VaultCouldNotSave, exception.Message));
        }

        Refresh();
    }

    /// <summary>
    /// Moves items into a folder, or out of every folder when it is empty.
    /// </summary>
    public async Task MoveItemsAsync(IReadOnlyList<Guid> ids, string folder)
    {
        if (store.Session == null || ids.Count == 0)
            return;

        Guid? selected = SelectedRow?.Id;

        try
        {
            await Task.Run(() => store.MoveItems(ids, folder));
            OpenFoldersHolding(folder);

            foreach (VaultItemRowViewModel row in allRows.Where(row => ids.Contains(row.Id)))
                Record(PersonalAction.Moved, row.Title);
        }
        catch (Exception exception) when (exception is ArgumentException or InvalidOperationException or KeyNotFoundException or IOException or UnauthorizedAccessException or VaultFormatException)
        {
            ShowNoticeText(Text(StringKeys.VaultCouldNotMoveTitle), formatter.Format(StringKeys.VaultCouldNotSave, exception.Message));
        }

        Refresh();

        if (selected != null && ids.Contains(selected.Value))
            SelectEntry(selected.Value);
    }

    /// <summary>
    /// Saves a copy of an item next to it, with its fields, tags, notes and files, but not
    /// its earlier values. The copy opens.
    /// </summary>
    public async Task DuplicateAsync(Guid id)
    {
        if (store.Session == null)
            return;

        IsWorking = true;

        try
        {
            VaultIndexEntry entry = await Task.Run(async () =>
            {
                using VaultItem source = store.Open(id);
                using VaultItem copy = new VaultItem { Id = Guid.NewGuid(), Type = source.Type, Title = Truncate(formatter.Format(StringKeys.VaultDuplicateTitle, source.Title)), Favourite = false, Folder = source.Folder, CreatedAt = timeProvider.GetUtcNow(), ExpiresAt = source.ExpiresAt, Notes = source.Notes.Copy() };
                copy.Tags.AddRange(source.Tags);

                foreach (VaultField field in source.Fields)
                    copy.Fields.Add(new VaultField(field.Name, field.Kind, field.Value.Copy()) { UsedAt = field.UsedAt });

                foreach (VaultAttachment attachment in source.Attachments)
                {
                    using MemoryStream plain = new MemoryStream();
                    await store.ReadAttachmentAsync(attachment.Id, plain, CancellationToken.None);
                    plain.Position = 0;
                    copy.Attachments.Add(await store.AddAttachmentAsync(plain, attachment.FileName, CancellationToken.None));
                    Array.Clear(plain.GetBuffer());
                }

                return store.Save(copy);
            });
            Record(PersonalAction.Created, entry.Title);
            Refresh();
            SelectEntry(entry.Id);
        }
        catch (Exception exception) when (exception is ArgumentException or InvalidOperationException or KeyNotFoundException or IOException or UnauthorizedAccessException or VaultFormatException)
        {
            ShowNoticeText(Text(StringKeys.VaultCouldNotSaveTitle), formatter.Format(StringKeys.VaultCouldNotSave, exception.Message));
        }
        finally
        {
            IsWorking = false;
        }
    }

    /// <summary>
    /// Starts a new item that will be saved in <paramref name="folder"/>.
    /// </summary>
    public void AddItemIn(VaultItemType type, string folder)
    {
        AddItemCommand.Execute(type);
        Editor?.SetFolder(folder);
    }
    #endregion

    #region Private Methods
    private string Text(string key)
    {
        return formatter.GetString(key);
    }

    private List<VaultMenuEntry> NewItemEntries(string folder)
    {
        return [.. newItemTypes.Select(choice => VaultMenuEntry.Command(Text(TypeKey(choice.Type)), choice.Glyph, () => AddItemIn(choice.Type, folder)))];
    }

    /// <summary>
    /// Where a folder can move: the top of the list and every folder that is not the folder
    /// itself or inside it. The folder it is in now is shown as Current.
    /// </summary>
    private List<VaultMenuEntry> FolderDestinations(string path)
    {
        string parent = VaultFolders.Parent(path);
        List<VaultMenuEntry> entries = [Destination(Text(StringKeys.VaultFolderTop), FolderGlyph, parent.Length == 0, () => MoveFolderAsync(path, string.Empty))];

        foreach (string folder in Sorted(store.Session?.Folders ?? []).Where(folder => !VaultFolders.IsInside(folder, path)))
            entries.Add(Destination(VaultFolderList.MenuLabel(folder), FolderGlyph, VaultFolders.Comparer.Equals(folder, parent), () => MoveFolderAsync(path, folder)));

        return entries;
    }

    private List<VaultMenuEntry> ItemDestinations(VaultItemRowViewModel row)
    {
        Guid id = row.Id;
        List<VaultMenuEntry> entries = [];

        foreach (string folder in Sorted(store.Session?.Folders ?? []))
            entries.Add(Destination(VaultFolderList.MenuLabel(folder), FolderGlyph, VaultFolders.Comparer.Equals(folder, row.Folder), () => MoveItemsAsync([id], folder)));

        if (entries.Count > 0)
            entries.Add(VaultMenuEntry.Separator());

        entries.Add(Destination(Text(StringKeys.VaultNoFolder), " ", row.Folder.Length == 0, () => MoveItemsAsync([id], string.Empty)));
        entries.Add(VaultMenuEntry.Command(Text(StringKeys.VaultMenuNewFolderEllipsis), NewFolderGlyph, () => RequestNewFolder(row.Folder, [id])));
        return entries;
    }

    private VaultMenuEntry Destination(string text, string glyph, bool isCurrent, Func<Task> move)
    {
        return VaultMenuEntry.Command(text, glyph, move, isCurrent ? Text(StringKeys.VaultMenuCurrent) : string.Empty, !isCurrent);
    }

    /// <summary>
    /// Opens the New folder dialog. When <paramref name="moveIds"/> is not empty those items
    /// move into the folder once it is made.
    /// </summary>
    private void RequestNewFolder(string parent, IReadOnlyList<Guid> moveIds)
    {
        PrepareNewFolder(parent);
        moveIntoNewFolder.Clear();
        moveIntoNewFolder.AddRange(moveIds);
        FolderDialogRequested?.Invoke(this, EventArgs.Empty);
    }

    private void RequestRenameFolder(string path)
    {
        PrepareRenameFolder(path);
        moveIntoNewFolder.Clear();
        FolderDialogRequested?.Invoke(this, EventArgs.Empty);
    }

    /// <summary>
    /// The items waiting to move into the folder the dialog creates; empty after.
    /// </summary>
    private List<Guid> TakeItemsForNewFolder()
    {
        List<Guid> ids = [.. moveIntoNewFolder];
        moveIntoNewFolder.Clear();
        return ids;
    }

    private async Task CopyFieldAsync(Guid id, string fieldName)
    {
        string title = allRows.FirstOrDefault(row => row.Id == id)?.Title ?? string.Empty;
        string? value = await Task.Run(() =>
        {
            using VaultItem item = store.Open(id);
            VaultField? field = item.Field(fieldName);
            return field == null || field.Value.IsEmpty ? null : field.Value.Reveal();
        });

        if (value == null)
            return;

        CopySecret(value, title);
    }

    private async Task OpenWebsiteAsync(Guid id)
    {
        string? address = await Task.Run(() =>
        {
            using VaultItem item = store.Open(id);
            return item.Field(VaultFieldNames.Website)?.Value.Reveal();
        });

        if (string.IsNullOrWhiteSpace(address))
            return;

        address = address.Trim();

        if (!address.Contains("://", StringComparison.Ordinal))
            address = "https://" + address;

        launcher.OpenWebPage(address);
    }

    private Task OnSelected(VaultItemRowViewModel row, Action<object?> command)
    {
        Select(row);
        command(null);
        return Task.CompletedTask;
    }

    private Task OnSelectedAsync(VaultItemRowViewModel row, Func<object?, Task> command)
    {
        Select(row);
        return command(null);
    }

    private void Select(VaultItemRowViewModel row)
    {
        if (Detail?.Item.Id == row.Id)
            return;

        SelectEntry(row.Id);
    }

    private IEnumerable<VaultItemRowViewModel> SortedItems(IEnumerable<VaultItemRowViewModel> rows)
    {
        return sortOrder switch
        {
            VaultSortOrder.LastChanged => rows.OrderByDescending(row => row.Entry.UpdatedAt).ThenBy(row => row.Title, StringComparer.CurrentCultureIgnoreCase),
            VaultSortOrder.Type => rows.OrderBy(row => TypeText(row.Entry), StringComparer.CurrentCultureIgnoreCase).ThenBy(row => row.Title, StringComparer.CurrentCultureIgnoreCase),
            _ => rows.OrderBy(row => row.Title, StringComparer.CurrentCultureIgnoreCase)
        };
    }
    #endregion

    #region Static Methods
    private static IEnumerable<string> Sorted(IEnumerable<string> folders)
    {
        return folders.OrderBy(VaultFolderList.MenuLabel, StringComparer.CurrentCultureIgnoreCase);
    }

    private static string Truncate(string title)
    {
        return title.Length <= VaultLimits.MaximumTitleLength ? title : title[..VaultLimits.MaximumTitleLength];
    }
    #endregion
}
