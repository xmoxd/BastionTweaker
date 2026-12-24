namespace Bastion.Windows.Storage.Sources;

/// <summary>
/// Finds git.exe on PATH, once, as a full path. Only absolute PATH entries count: an
/// empty or relative entry would resolve against the current folder, where a planted
/// git.exe could otherwise be picked up.
/// </summary>
public static class GitExecutableLocator
{
    #region Constants
    private const string GitFileName = "git.exe";
    #endregion

    #region Static Methods
    /// <summary>
    /// Returns the full path of git.exe in the first absolute PATH entry that holds it,
    /// or null when there is none.
    /// </summary>
    public static string? Find(string? pathVariable)
    {
        if (string.IsNullOrEmpty(pathVariable))
            return null;

        foreach (string rawEntry in pathVariable.Split(Path.PathSeparator))
        {
            string entry = rawEntry.Trim().Trim('"');

            if (entry.Length == 0 || !Path.IsPathFullyQualified(entry))
                continue;

            string candidate = Path.Join(entry, GitFileName);

            if (File.Exists(candidate))
                return Path.GetFullPath(candidate);
        }

        return null;
    }
    #endregion
}
