using System.Security.Principal;
using Bastion.Core.Enums;
using Bastion.Tests.Doubles;
using Bastion.Windows.Startup;
using Microsoft.Win32;

namespace Bastion.Tests.Windows;

/// <summary>
/// Rule 4: per-user changes go to the hive of the account signed in to the desktop, found
/// from the shell's token, not to the account Bastion runs as.
/// </summary>
public sealed class DesktopUserWorkflowTests
{
    #region Public Methods
    [Fact]
    public void TheCurrentUsersKeysAreTheDesktopUsersHiveNotTheProcesses()
    {
        using WindowsIdentity process = WindowsIdentity.GetCurrent();
        string processSid = process.User!.Value;
        Assert.NotEqual(FixedDesktopUser.AlexSid, processSid);

        (RegistryHive hive, string path) = WindowsRegistryAccess.Resolve(RegistryRoot.CurrentUser, @"Software\Microsoft\Windows\CurrentVersion\Run", FixedDesktopUser.AlexSid);

        Assert.Equal(RegistryHive.Users, hive);
        Assert.Equal(FixedDesktopUser.AlexSid + @"\Software\Microsoft\Windows\CurrentVersion\Run", path);
        Assert.DoesNotContain(processSid, path, StringComparison.Ordinal);
    }

    [Fact]
    public void MachineKeysAreUnchanged()
    {
        (RegistryHive hive, string path) = WindowsRegistryAccess.Resolve(RegistryRoot.LocalMachine, @"SOFTWARE\Contoso", FixedDesktopUser.AlexSid);

        Assert.Equal((RegistryHive.LocalMachine, @"SOFTWARE\Contoso"), (hive, path));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData(@"S-1-5-21-1\..\S-1-5-18")]
    [InlineData(".DEFAULT")]
    public void WithoutAValidDesktopUserNothingPerUserIsWritten(string? sid)
    {
        Assert.Throws<UnauthorizedAccessException>(() => WindowsRegistryAccess.Resolve(RegistryRoot.CurrentUser, @"Software\Contoso", sid));
    }

    [Fact]
    public void WithoutADesktopUserReadingFindsNothing()
    {
        WindowsRegistryAccess registry = new WindowsRegistryAccess(new FixedDesktopUser { Account = null });

        Assert.Empty(registry.ReadStrings(RegistryRoot.CurrentUser, @"Software\Microsoft\Windows\CurrentVersion\Run"));
        Assert.Throws<UnauthorizedAccessException>(() => registry.WriteValue(RegistryRoot.CurrentUser, @"Software\Contoso", "Value", new Bastion.Core.Models.RegistryValueData(RegistryValueType.Dword, "1")));
    }
    #endregion
}
