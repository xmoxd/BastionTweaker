using System.Security.AccessControl;
using System.Security.Principal;

namespace Bastion.EndToEnd.Machine;

/// <summary>
/// Where Bastion keeps the vault and the subscriptions: in the signed-in user's own
/// profile. The runner runs as that user (elevated), so its LocalApplicationData is the
/// same folder Bastion uses.
/// </summary>
public static class PersonalFolders
{
    #region Static Methods
    public static string Root()
    {
        return Path.Join(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Bastion");
    }

    public static string Vault()
    {
        return Path.Join(Root(), "Vault");
    }

    public static string VaultFile()
    {
        return Path.Join(Vault(), "vault.bastion");
    }

    public static string Backups()
    {
        return Path.Join(Vault(), "backups");
    }

    public static string Attachments()
    {
        return Path.Join(Vault(), "attachments");
    }

    public static string Subscriptions()
    {
        return Path.Join(Root(), "Subscriptions");
    }

    public static string History()
    {
        return Path.Join(Root(), "History");
    }

    /// <summary>
    /// The account that owns the file. Bastion does its personal file work as the desktop
    /// user, so its files belong to that user, not to the Administrators group the runner's
    /// own files belong to.
    /// </summary>
    public static string Owner(string path)
    {
        FileSystemSecurity security = File.Exists(path) ? new FileInfo(path).GetAccessControl() : new DirectoryInfo(path).GetAccessControl();
        IdentityReference? owner = security.GetOwner(typeof(SecurityIdentifier));
        return owner?.Value ?? string.Empty;
    }

    public static string UserSid()
    {
        return WindowsIdentity.GetCurrent().User?.Value ?? string.Empty;
    }

    /// <summary>
    /// Removes the vault and subscriptions left by an earlier run, so the first step sees a
    /// first run.
    /// </summary>
    public static void Clear()
    {
        Seed.Remove(Vault());
        Seed.Remove(Subscriptions());
    }
    #endregion
}
