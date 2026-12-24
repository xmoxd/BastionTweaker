using System.Security.AccessControl;
using System.Security.Principal;

namespace Bastion.Windows.Security;

/// <summary>
/// Decides whether a folder's access list lets only administrators and SYSTEM change it.
/// An elevated Bastion reads its own data back and acts on it, and it starts its agent
/// from the installed folder, so a folder any other account could write to would let
/// that account steer an administrator.
///
/// The check reads the owner and every allow entry, inherited or not, including entries
/// that only apply to what is created inside. Deny entries are ignored: they can only
/// take rights away.
/// </summary>
public static class AdministratorsOnlyPolicy
{
    #region Constants
    /// <summary>
    /// Every right that changes a folder, what is in it, or who may change it.
    /// </summary>
    private const FileSystemRights WriteRights = FileSystemRights.WriteData | FileSystemRights.AppendData | FileSystemRights.WriteExtendedAttributes | FileSystemRights.WriteAttributes | FileSystemRights.Delete | FileSystemRights.DeleteSubdirectoriesAndFiles | FileSystemRights.ChangePermissions | FileSystemRights.TakeOwnership;
    #endregion

    #region Static Fields
    private static readonly SecurityIdentifier administrators = new SecurityIdentifier(WellKnownSidType.BuiltinAdministratorsSid, null);
    private static readonly SecurityIdentifier system = new SecurityIdentifier(WellKnownSidType.LocalSystemSid, null);
    private static readonly SecurityIdentifier users = new SecurityIdentifier(WellKnownSidType.BuiltinUsersSid, null);
    #endregion

    #region Static Methods
    /// <summary>
    /// The access list Bastion gives its own folders: administrators and SYSTEM may do
    /// anything, users may read and list, nothing is inherited from the parent and the
    /// owner is the Administrators group.
    /// </summary>
    public static DirectorySecurity CreateSecurity()
    {
        DirectorySecurity security = new DirectorySecurity();
        security.SetAccessRuleProtection(true, false);
        security.SetOwner(administrators);
        const InheritanceFlags inheritance = InheritanceFlags.ContainerInherit | InheritanceFlags.ObjectInherit;
        security.AddAccessRule(new FileSystemAccessRule(administrators, FileSystemRights.FullControl, inheritance, PropagationFlags.None, AccessControlType.Allow));
        security.AddAccessRule(new FileSystemAccessRule(system, FileSystemRights.FullControl, inheritance, PropagationFlags.None, AccessControlType.Allow));
        security.AddAccessRule(new FileSystemAccessRule(users, FileSystemRights.ReadAndExecute, inheritance, PropagationFlags.None, AccessControlType.Allow));
        return security;
    }

    /// <summary>
    /// Null when only administrators and SYSTEM can change the folder; otherwise the
    /// reason in plain words, naming the account that could.
    /// </summary>
    public static string? FindProblem(FileSystemSecurity security)
    {
        IdentityReference? owner = security.GetOwner(typeof(SecurityIdentifier));

        if (owner is not SecurityIdentifier ownerSid || !IsTrusted(ownerSid))
            return $"It is owned by {Describe(owner)}, not by the Administrators group or SYSTEM.";

        foreach (FileSystemAccessRule rule in security.GetAccessRules(true, true, typeof(SecurityIdentifier)).OfType<FileSystemAccessRule>())
        {
            if (rule.AccessControlType != AccessControlType.Allow)
                continue;

            if ((rule.FileSystemRights & WriteRights) == 0)
                continue;

            if (rule.IdentityReference is SecurityIdentifier sid && IsTrusted(sid))
                continue;

            return $"{Describe(rule.IdentityReference)} can change it.";
        }

        return null;
    }

    private static bool IsTrusted(SecurityIdentifier sid)
    {
        return sid.Equals(administrators) || sid.Equals(system);
    }

    private static string Describe(IdentityReference? identity)
    {
        if (identity == null)
            return "an unknown account";

        try
        {
            return identity.Translate(typeof(NTAccount)).Value;
        }
        catch (IdentityNotMappedException)
        {
            return identity.Value;
        }
        catch (SystemException)
        {
            return identity.Value;
        }
    }
    #endregion
}
