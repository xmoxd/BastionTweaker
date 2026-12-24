using System.Security.Principal;
using Bastion.Core.Enums;
using Bastion.Core.Models;
using Bastion.Tests.Doubles;
using Bastion.Windows.Apps;
using Microsoft.Win32;

namespace Bastion.Tests.Apps;

/// <summary>
/// The per-user Installed apps list comes from the account signed in to the desktop, found
/// from the shell, and never from the account Bastion runs as. Here the two are told apart
/// by giving the desktop a different account than the one running the tests. Only reading.
/// </summary>
public sealed class DesktopUserAppsTests
{
    #region Public Methods
    [Fact]
    public void TheDesktopUsersListIsUnderHkeyUsersForThatAccount()
    {
        Assert.Equal(FixedDesktopUser.AlexSid + @"\SOFTWARE\Microsoft\Windows\CurrentVersion\Uninstall", DesktopUserUninstallKey.Locate(FixedDesktopUser.AlexSid));
        Assert.Null(DesktopUserUninstallKey.Locate(null));
        Assert.Null(DesktopUserUninstallKey.Locate(@"..\S-1-5-18"));
    }

    [Fact]
    public void AnotherDesktopAccountMeansThisAccountsOwnAppsAreNotListed()
    {
        string ownSid = WindowsIdentity.GetCurrent().User!.Value;
        Assert.NotEqual(FixedDesktopUser.AlexSid, ownSid);

        IReadOnlyList<UninstallEntry> entries = new WindowsUninstallRegistry(new FixedDesktopUser()).ReadAll();

        Assert.DoesNotContain(entries, entry => entry.Scope == UninstallScope.User);
    }

    [Fact]
    public void WhenThisAccountIsOnTheDesktopItsOwnAppsAreListed()
    {
        string ownSid = WindowsIdentity.GetCurrent().User!.Value;
        FixedDesktopUser desktop = new FixedDesktopUser { Account = new DesktopAccount(ownSid, Environment.UserName, string.Empty) };
        using RegistryKey? own = Registry.CurrentUser.OpenSubKey(DesktopUserUninstallKey.UninstallKeyPath);
        int ownCount = own?.GetSubKeyNames().Length ?? 0;

        IReadOnlyList<UninstallEntry> entries = new WindowsUninstallRegistry(desktop).ReadAll();

        Assert.Equal(ownCount, entries.Count(entry => entry.Scope == UninstallScope.User));
    }

    [Fact]
    public void WithoutADesktopUserThereAreNoPerUserApps()
    {
        IReadOnlyList<UninstallEntry> entries = new WindowsUninstallRegistry(new FixedDesktopUser { Account = null }).ReadAll();

        Assert.DoesNotContain(entries, entry => entry.Scope == UninstallScope.User);
    }
    #endregion
}
