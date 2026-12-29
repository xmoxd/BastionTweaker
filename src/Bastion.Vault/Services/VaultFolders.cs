namespace Bastion.Vault.Services;

/// <summary>
/// The rules for vault folders. A folder is a path of names joined by "/", such as
/// "Work/Clients"; the empty path is the top of the vault, where items in no folder sit.
/// Names are compared without regard to case, so "Work" and "work" are the same folder.
/// </summary>
public static class VaultFolders
{
    #region Constants
    public const char Separator = '/';
    public const int MaximumNameLength = 100;
    public const int MaximumDepth = 10;
    public const int MaximumFolderCount = 1_000;
    #endregion

    #region Static Fields
    public static readonly StringComparer Comparer = StringComparer.OrdinalIgnoreCase;
    #endregion

    #region Static Methods
    /// <summary>
    /// The name trimmed, or null when it cannot be a folder name: empty, too long, or with
    /// "/" or a control character in it.
    /// </summary>
    public static string? CleanName(string? name)
    {
        string trimmed = (name ?? string.Empty).Trim();

        if (trimmed.Length == 0 || trimmed.Length > MaximumNameLength || trimmed.Contains(Separator, StringComparison.Ordinal) || trimmed.Any(char.IsControl))
            return null;

        return trimmed;
    }

    /// <summary>
    /// True for the top of the vault and for a path whose every name is already clean and
    /// that is no deeper than <see cref="MaximumDepth"/>.
    /// </summary>
    public static bool IsValidPath(string? path)
    {
        if (path == null)
            return false;

        if (path.Length == 0)
            return true;

        string[] names = path.Split(Separator);
        return names.Length <= MaximumDepth && names.All(name => string.Equals(CleanName(name), name, StringComparison.Ordinal));
    }

    public static string Join(string parent, string name)
    {
        return parent.Length == 0 ? name : parent + Separator + name;
    }

    /// <summary>
    /// The folder that holds <paramref name="path"/>; the empty path for a top-level folder.
    /// </summary>
    public static string Parent(string path)
    {
        int last = path.LastIndexOf(Separator);
        return last < 0 ? string.Empty : path[..last];
    }

    public static string Name(string path)
    {
        int last = path.LastIndexOf(Separator);
        return last < 0 ? path : path[(last + 1)..];
    }

    public static int Depth(string path)
    {
        return path.Length == 0 ? 0 : path.Count(character => character == Separator) + 1;
    }

    /// <summary>
    /// True when <paramref name="path"/> is <paramref name="folder"/> or a folder inside it.
    /// Every path is inside the top of the vault.
    /// </summary>
    public static bool IsInside(string path, string folder)
    {
        if (folder.Length == 0)
            return true;

        return Comparer.Equals(path, folder) || path.StartsWith(folder + Separator, StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>
    /// <paramref name="path"/> with the start <paramref name="from"/> replaced by
    /// <paramref name="to"/>; <paramref name="path"/> must be inside <paramref name="from"/>.
    /// </summary>
    public static string Rebase(string path, string from, string to)
    {
        string rest = from.Length == 0 ? path : path.Length == from.Length ? string.Empty : path[(from.Length + 1)..];

        if (rest.Length == 0)
            return to;

        return to.Length == 0 ? rest : to + Separator + rest;
    }

    /// <summary>
    /// The folders with every folder that holds one of them added, each once (the first
    /// spelling wins), sorted by name. Paths that are not valid are left out.
    /// </summary>
    public static List<string> Complete(IEnumerable<string> folders)
    {
        Dictionary<string, string> found = new Dictionary<string, string>(Comparer);

        foreach (string folder in folders.Where(folder => folder.Length > 0 && IsValidPath(folder)))
        {
            string current = folder;

            while (current.Length > 0)
            {
                found.TryAdd(current, current);
                current = Parent(current);
            }
        }

        return [.. found.Values.Order(Comparer)];
    }
    #endregion
}
