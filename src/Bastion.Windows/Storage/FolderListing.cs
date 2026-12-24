namespace Bastion.Windows.Storage;

/// <summary>
/// Lists the direct contents of one folder for detectors, leaving out links and
/// returning nothing when the folder is missing or cannot be read.
/// </summary>
internal static class FolderListing
{
    #region Static Fields
    private static readonly EnumerationOptions topLevelOptions = new EnumerationOptions { IgnoreInaccessible = true, AttributesToSkip = FileAttributes.ReparsePoint, RecurseSubdirectories = false };
    #endregion

    #region Static Methods
    public static List<string> ListFolders(string parentFolder, string searchPattern)
    {
        if (!Directory.Exists(parentFolder))
            return [];

        try
        {
            return Directory.EnumerateDirectories(parentFolder, searchPattern, topLevelOptions).Order(StringComparer.OrdinalIgnoreCase).ToList();
        }
        catch (UnauthorizedAccessException)
        {
            return [];
        }
        catch (IOException)
        {
            return [];
        }
    }

    public static List<string> ListFiles(string parentFolder, string searchPattern)
    {
        if (!Directory.Exists(parentFolder))
            return [];

        try
        {
            return Directory.EnumerateFiles(parentFolder, searchPattern, topLevelOptions).Order(StringComparer.OrdinalIgnoreCase).ToList();
        }
        catch (UnauthorizedAccessException)
        {
            return [];
        }
        catch (IOException)
        {
            return [];
        }
    }

    /// <summary>
    /// Reads the lines of a small text file, or nothing when it cannot be read.
    /// </summary>
    public static List<string> ReadLines(string filePath)
    {
        try
        {
            return File.Exists(filePath) ? File.ReadAllLines(filePath).ToList() : [];
        }
        catch (UnauthorizedAccessException)
        {
            return [];
        }
        catch (IOException)
        {
            return [];
        }
    }

    /// <summary>
    /// Reads "key=value" lines, as in Android .ini files, with keys matched without regard
    /// to case. Later keys win.
    /// </summary>
    public static Dictionary<string, string> ReadKeyValues(string filePath)
    {
        Dictionary<string, string> values = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);

        foreach (string line in ReadLines(filePath))
        {
            int separatorIndex = line.IndexOf('=', StringComparison.Ordinal);

            if (separatorIndex > 0)
                values[line.Substring(0, separatorIndex).Trim()] = line.Substring(separatorIndex + 1).Trim();
        }

        return values;
    }
    #endregion
}
