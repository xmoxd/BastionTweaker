using System.Security.Principal;
using Bastion.Tests.Fixtures;
using Bastion.Windows.Processes;
using Bastion.Windows.UserFiles;

namespace Bastion.Tests.Windows;

/// <summary>
/// File work for the vault and subscriptions runs as the person at the desktop. These
/// run only where a Windows shell exists, as on a developer's own desktop.
/// </summary>
public sealed class DesktopUserRightsTests
{
    #region Public Methods
    [Fact]
    public void WorkRunsImpersonatingTheShellsUserAndStopsAfterwards()
    {
        DesktopAccountRequired();
        DesktopUserRights rights = new DesktopUserRights();
        string shellSid = new ShellDesktopUser().Find()!.Sid;

        (string? sid, TokenImpersonationLevel level) = rights.Run(() =>
        {
            using WindowsIdentity? impersonated = WindowsIdentity.GetCurrent(true);
            return (impersonated?.User?.Value, impersonated?.ImpersonationLevel ?? TokenImpersonationLevel.None);
        });

        Assert.Equal(shellSid, sid);
        Assert.Equal(TokenImpersonationLevel.Impersonation, level);
        Assert.Null(WindowsIdentity.GetCurrent(true));
    }

    /// <summary>
    /// A file written while acting as the desktop user gets the owner that user's token gives
    /// new files: the user on an ordinary desktop, or the Administrators group where the shell
    /// itself runs elevated, as on a build machine signed in as the built-in Administrator.
    /// </summary>
    [Fact]
    public void FilesWrittenWhileImpersonatingAreOwnedAsTheDesktopUsersTokenSays()
    {
        DesktopAccountRequired();
        using TemporaryFolder folder = new TemporaryFolder();
        DesktopUserRights rights = new DesktopUserRights();
        string path = folder.PathOf("owned.dat");

        string? tokenOwner = rights.Run(() =>
        {
            string root = SafeUserFiles.EnsureFolder(folder.Root);
            SafeUserFiles.WriteAll(path, root, [1, 2, 3]);
            using WindowsIdentity? impersonated = WindowsIdentity.GetCurrent(true);
            return impersonated?.Owner?.Value;
        });

        string? owner = new FileInfo(path).GetAccessControl().GetOwner(typeof(SecurityIdentifier))?.Value;
        Assert.NotNull(tokenOwner);
        Assert.Equal(tokenOwner, owner);
    }

    [Fact]
    public void TheDesktopUsersOwnFoldersAreFoundFromTheirToken()
    {
        DesktopAccountRequired();
        DesktopUserRights rights = new DesktopUserRights();

        Assert.True(Directory.Exists(rights.KnownFolder(KnownFolders.LocalAppData)));
        Assert.True(Directory.Exists(rights.KnownFolder(KnownFolders.Documents)));
        Assert.Equal(new CurrentUserRights().KnownFolder(KnownFolders.Desktop), rights.KnownFolder(KnownFolders.Desktop));
    }

    [Fact]
    public void ProtectedDataReadsBackOnlyForTheSamePurpose()
    {
        byte[] sealedBytes = UserDataProtection.Protect([1, 2, 3], [7]);

        Assert.Equal([1, 2, 3], UserDataProtection.Unprotect(sealedBytes, [7]));
        Assert.Null(UserDataProtection.Unprotect(sealedBytes, [8]));
    }
    #endregion

    #region Static Methods
    private static void DesktopAccountRequired()
    {
        // Build machines run tests as a service account with no desktop shell.
        if (new ShellDesktopUser().Find()?.Sid != WindowsIdentity.GetCurrent().User?.Value)
            Assert.Skip("There is no desktop shell signed in as the account running the tests.");
    }
    #endregion
}
