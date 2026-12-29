using System.Security;
using Bastion.Windows.Install;

namespace Bastion.Windows.AutoScan;

/// <summary>
/// The Task Scheduler XML of Start when I sign in. It starts BastionTweaker.exe in the
/// installed folder with the one fixed word "--background", for one person only: the
/// trigger and the account are that person's, so other people who sign in to the PC are
/// not affected. It runs with highest privileges, so no permission prompt appears, and
/// it never stops Bastion on its own.
/// </summary>
public static class SignInStartTaskDefinition
{
    #region Constants
    public const string TaskNamePrefix = "Open at sign-in";
    public const string Arguments = "--background";
    public const string AppFileName = "BastionTweaker.exe";
    #endregion

    #region Static Methods
    /// <summary>
    /// One task a person, named after their account so two people's tasks never meet.
    /// </summary>
    public static string TaskName(string userName)
    {
        return $"{TaskNamePrefix} ({userName})";
    }

    /// <summary>
    /// The task for the account <paramref name="userSid"/>, starting Bastion in
    /// <paramref name="installedFolder"/>, which callers take only from
    /// <see cref="InstallLocation.InstalledFolder"/>.
    /// </summary>
    public static string Build(string userSid, string installedFolder)
    {
        string app = SecurityElement.Escape(Path.Join(installedFolder, AppFileName));
        string folder = SecurityElement.Escape(installedFolder);
        string user = SecurityElement.Escape(userSid);

        return $"""
            <?xml version="1.0" encoding="UTF-16"?>
            <Task version="1.2" xmlns="http://schemas.microsoft.com/windows/2004/02/mit/task">
              <RegistrationInfo>
                <Author>Bastion Tweaker</Author>
                <Description>Opens Bastion Tweaker in the notification area after you sign in.</Description>
              </RegistrationInfo>
              <Triggers><LogonTrigger><Enabled>true</Enabled><UserId>{user}</UserId><Delay>PT10S</Delay></LogonTrigger></Triggers>
              <Principals>
                <Principal id="Person">
                  <UserId>{user}</UserId>
                  <LogonType>InteractiveToken</LogonType>
                  <RunLevel>HighestAvailable</RunLevel>
                </Principal>
              </Principals>
              <Settings>
                <MultipleInstancesPolicy>IgnoreNew</MultipleInstancesPolicy>
                <DisallowStartIfOnBatteries>false</DisallowStartIfOnBatteries>
                <StopIfGoingOnBatteries>false</StopIfGoingOnBatteries>
                <StartWhenAvailable>false</StartWhenAvailable>
                <RunOnlyIfNetworkAvailable>false</RunOnlyIfNetworkAvailable>
                <AllowStartOnDemand>true</AllowStartOnDemand>
                <Enabled>true</Enabled>
                <Hidden>false</Hidden>
                <ExecutionTimeLimit>PT0S</ExecutionTimeLimit>
                <Priority>5</Priority>
              </Settings>
              <Actions Context="Person">
                <Exec>
                  <Command>"{app}"</Command>
                  <Arguments>{Arguments}</Arguments>
                  <WorkingDirectory>{folder}</WorkingDirectory>
                </Exec>
              </Actions>
            </Task>
            """;
    }
    #endregion
}
