using System.Security.AccessControl;
using Bastion.Windows.Security;

namespace Bastion.Windows.Install;

/// <summary>
/// Checks the installed folder the way the scheduled tasks rely on it: the folder, every
/// folder inside it and every file are owned by the Administrators group or SYSTEM, only
/// those two can change them, and none of them is a link to somewhere else.
/// </summary>
public static class InstalledFolderCheck
{
    #region Static Methods
    /// <summary>
    /// Null when the folder passes; otherwise the first problem, naming the item.
    /// </summary>
    public static string? FindProblem(string folder)
    {
        if (!Directory.Exists(folder))
            return $"{folder} does not exist.";

        string? problem = FindItemProblem(folder, folder);

        if (problem != null)
            return problem;

        System.IO.EnumerationOptions options = new System.IO.EnumerationOptions { RecurseSubdirectories = true, AttributesToSkip = 0, IgnoreInaccessible = false };

        foreach (string path in Directory.EnumerateFileSystemEntries(folder, "*", options))
        {
            problem = FindItemProblem(folder, path);

            if (problem != null)
                return problem;
        }

        return null;
    }

    private static string? FindItemProblem(string folder, string path)
    {
        string name = string.Equals(folder, path, StringComparison.OrdinalIgnoreCase) ? folder : Path.GetRelativePath(folder, path);

        if (TrustedDataFolder.IsLink(path))
            return $"{name} is a link to somewhere else.";

        FileSystemSecurity security = Directory.Exists(path)
            ? new DirectoryInfo(path).GetAccessControl(AccessControlSections.Owner | AccessControlSections.Access)
            : new FileInfo(path).GetAccessControl(AccessControlSections.Owner | AccessControlSections.Access);
        string? problem = AdministratorsOnlyPolicy.FindProblem(security);
        return problem == null ? null : $"{name}: {problem}";
    }
    #endregion
}
