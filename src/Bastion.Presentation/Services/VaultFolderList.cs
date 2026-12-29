using Bastion.Presentation.ViewModels;
using Bastion.Vault.Services;

namespace Bastion.Presentation.Services;

/// <summary>
/// Lays out the vault list as a tree: at each level the folders come first, by name, then
/// the items, in the order they are given. A closed folder hides what is inside it. While
/// the list is filtered only the folders that hold a match are shown.
/// Figma: Vault - Folders in the list.
/// </summary>
public static class VaultFolderList
{
    #region Static Methods
    /// <summary>
    /// A folder's path as the person reads it in a list of folders: "Work / Clients".
    /// </summary>
    public static string Label(string path)
    {
        return path.Replace(VaultFolders.Separator.ToString(), " / ", StringComparison.Ordinal);
    }

    /// <summary>
    /// A folder's path as a menu shows it: "Work › Clients".
    /// </summary>
    public static string MenuLabel(string path)
    {
        return path.Replace(VaultFolders.Separator.ToString(), " \u203A ", StringComparison.Ordinal);
    }

    /// <summary>
    /// The rows to show, folders and items mixed. <paramref name="rowOf"/> gives the row for
    /// a folder, so a folder keeps its row between refreshes, and <paramref name="isOpen"/>
    /// says whether a folder is open.
    /// </summary>
    public static List<object> Build(IReadOnlyList<string> folders, IReadOnlyList<VaultItemRowViewModel> items, bool filtering, Func<string, VaultFolderRowViewModel> rowOf, Func<string, bool> isOpen)
    {
        Dictionary<string, int> counts = new Dictionary<string, int>(VaultFolders.Comparer);

        foreach (VaultItemRowViewModel item in items)
        {
            string folder = item.Folder;

            while (folder.Length > 0)
            {
                counts[folder] = counts.GetValueOrDefault(folder) + 1;
                folder = VaultFolders.Parent(folder);
            }
        }

        Dictionary<string, List<string>> childFolders = new Dictionary<string, List<string>>(VaultFolders.Comparer);

        foreach (string folder in folders.Where(folder => !filtering || counts.ContainsKey(folder)))
        {
            string parent = VaultFolders.Parent(folder);

            if (!childFolders.TryGetValue(parent, out List<string>? list))
            {
                list = [];
                childFolders[parent] = list;
            }

            list.Add(folder);
        }

        Dictionary<string, List<VaultItemRowViewModel>> childItems = new Dictionary<string, List<VaultItemRowViewModel>>(VaultFolders.Comparer);

        foreach (VaultItemRowViewModel item in items)
        {
            if (!childItems.TryGetValue(item.Folder, out List<VaultItemRowViewModel>? list))
            {
                list = [];
                childItems[item.Folder] = list;
            }

            list.Add(item);
        }

        List<object> rows = [];
        AddLevel(string.Empty, rows, childFolders, childItems, counts, rowOf, isOpen);
        return rows;
    }

    /// <summary>
    /// Changes <paramref name="target"/> into <paramref name="desired"/> with as few inserts
    /// and removals as it can, so the list keeps its place and its selection.
    /// </summary>
    public static void Sync(IList<object> target, IReadOnlyList<object> desired)
    {
        for (int index = 0; index < desired.Count; index++)
        {
            if (index < target.Count && ReferenceEquals(target[index], desired[index]))
                continue;

            int found = IndexOf(target, desired[index], index + 1);

            if (found < 0)
            {
                target.Insert(index, desired[index]);
                continue;
            }

            for (int remove = found - 1; remove >= index; remove--)
                target.RemoveAt(remove);
        }

        while (target.Count > desired.Count)
            target.RemoveAt(target.Count - 1);
    }

    private static void AddLevel(string parent, List<object> rows, Dictionary<string, List<string>> childFolders, Dictionary<string, List<VaultItemRowViewModel>> childItems, Dictionary<string, int> counts, Func<string, VaultFolderRowViewModel> rowOf, Func<string, bool> isOpen)
    {
        if (childFolders.TryGetValue(parent, out List<string>? folders))
        {
            foreach (string folder in folders.OrderBy(VaultFolders.Name, StringComparer.CurrentCultureIgnoreCase))
            {
                VaultFolderRowViewModel row = rowOf(folder);
                row.Count = counts.GetValueOrDefault(folder);
                row.IsOpen = isOpen(folder);
                rows.Add(row);

                if (row.IsOpen)
                    AddLevel(folder, rows, childFolders, childItems, counts, rowOf, isOpen);
            }
        }

        if (childItems.TryGetValue(parent, out List<VaultItemRowViewModel>? items))
            rows.AddRange(items);
    }

    private static int IndexOf(IList<object> list, object value, int start)
    {
        for (int index = start; index < list.Count; index++)
        {
            if (ReferenceEquals(list[index], value))
                return index;
        }

        return -1;
    }
    #endregion
}
