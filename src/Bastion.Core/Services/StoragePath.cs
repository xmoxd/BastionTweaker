namespace Bastion.Core.Services;

/// <summary>
/// Path helpers shared by the storage scan. Paths are compared without regard to
/// case, as Windows file systems do.
/// </summary>
public static class StoragePath
{
    #region Static Methods
    /// <summary>
    /// Returns the full path without a trailing separator, except for a drive root,
    /// which keeps it (C:\).
    /// </summary>
    public static string Normalize(string path)
    {
        string fullPath = Path.GetFullPath(path);
        return Path.TrimEndingDirectorySeparator(fullPath);
    }

    /// <summary>
    /// Returns true when the path is the folder itself or anything inside it.
    /// </summary>
    public static bool IsSameOrInside(string path, string folder)
    {
        string normalizedPath = Normalize(path);
        string normalizedFolder = Normalize(folder);

        if (string.Equals(normalizedPath, normalizedFolder, StringComparison.OrdinalIgnoreCase))
            return true;

        if (!normalizedPath.StartsWith(normalizedFolder, StringComparison.OrdinalIgnoreCase))
            return false;

        if (Path.EndsInDirectorySeparator(normalizedFolder))
            return true;

        return normalizedPath[normalizedFolder.Length] == Path.DirectorySeparatorChar;
    }

    /// <summary>
    /// Returns true when one path is the other or lies inside it, in either direction.
    /// </summary>
    public static bool Overlaps(string first, string second)
    {
        return IsSameOrInside(first, second) || IsSameOrInside(second, first);
    }

    /// <summary>
    /// Normalizes the paths and drops empty entries and duplicates, keeping the
    /// first spelling of each.
    /// </summary>
    public static List<string> DistinctPaths(IEnumerable<string?> paths)
    {
        List<string> result = [];

        foreach (string? path in paths)
        {
            if (string.IsNullOrWhiteSpace(path))
                continue;

            string normalized = Normalize(path);

            if (!result.Contains(normalized, StringComparer.OrdinalIgnoreCase))
                result.Add(normalized);
        }

        return result;
    }
    #endregion
}
