using System.Security.AccessControl;
using System.Security.Principal;

namespace Bastion.EndToEnd.Machine;

/// <summary>
/// Reads a file's or folder's access list: who other than administrators, SYSTEM and
/// TrustedInstaller may change it, and the whole list as text for the log.
/// </summary>
public static class AccessList
{
    #region Constants
    private const string Administrators = "S-1-5-32-544";
    private const string LocalSystem = "S-1-5-18";
    private const string TrustedInstaller = "S-1-5-80-956008885-3418522649-1831038044-1853292631-2271478464";
    private const FileSystemRights WriteRights = FileSystemRights.WriteData | FileSystemRights.AppendData | FileSystemRights.WriteExtendedAttributes | FileSystemRights.WriteAttributes | FileSystemRights.Delete | FileSystemRights.DeleteSubdirectoriesAndFiles | FileSystemRights.ChangePermissions | FileSystemRights.TakeOwnership;
    #endregion

    #region Static Fields
    private static readonly string[] trusted = [Administrators, LocalSystem, TrustedInstaller];
    #endregion

    #region Static Methods
    /// <summary>
    /// Every account besides administrators, SYSTEM and TrustedInstaller that may change
    /// the path, with the rights it has.
    /// </summary>
    public static IReadOnlyList<string> OtherWriters(string path)
    {
        List<string> writers = [];

        foreach (FileSystemAccessRule rule in Rules(path))
        {
            string sid = rule.IdentityReference.Value;

            if (rule.AccessControlType == AccessControlType.Allow && (rule.FileSystemRights & WriteRights) != 0 && !trusted.Contains(sid, StringComparer.Ordinal))
                writers.Add($"{Name(sid)} ({rule.FileSystemRights})");
        }

        return writers;
    }

    /// <summary>
    /// The owner and every entry, as "owner X; allow Y: rights (inherited)".
    /// </summary>
    public static string Describe(string path)
    {
        FileSystemSecurity security = Security(path);
        string owner = security.GetOwner(typeof(SecurityIdentifier))?.Value ?? "(none)";
        IEnumerable<string> entries = Rules(path).Select(rule => $"{rule.AccessControlType.ToString().ToLowerInvariant()} {Name(rule.IdentityReference.Value)}: {rule.FileSystemRights}{(rule.IsInherited ? " (inherited)" : string.Empty)}");
        return $"owner {Name(owner)}; {string.Join("; ", entries)}";
    }

    public static bool IsOwnedByAdministrators(string path)
    {
        string? owner = Security(path).GetOwner(typeof(SecurityIdentifier))?.Value;
        return string.Equals(owner, Administrators, StringComparison.Ordinal) || string.Equals(owner, LocalSystem, StringComparison.Ordinal);
    }

    public static string Name(string sid)
    {
        try
        {
            return new SecurityIdentifier(sid).Translate(typeof(NTAccount)).Value;
        }
        catch (IdentityNotMappedException)
        {
            return sid;
        }
    }

    private static FileSystemSecurity Security(string path)
    {
        return Directory.Exists(path) ? new DirectoryInfo(path).GetAccessControl() : new FileInfo(path).GetAccessControl();
    }

    private static IEnumerable<FileSystemAccessRule> Rules(string path)
    {
        return Security(path).GetAccessRules(true, true, typeof(SecurityIdentifier)).Cast<FileSystemAccessRule>();
    }
    #endregion
}
