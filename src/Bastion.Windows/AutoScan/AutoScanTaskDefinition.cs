using System.Security;
using Bastion.Core.Enums;
using Bastion.Core.Services;
using Bastion.Windows.Install;

namespace Bastion.Windows.AutoScan;

/// <summary>
/// The Task Scheduler XML of an automatic scan task. The program is always
/// Bastion.Background.exe in the installed folder, a Windows program with no console
/// window, and the argument is one fixed word ("sign-in", "weekly" or "game-watch"): nothing in the
/// command line comes from a folder a normal process can change. The task runs for administrators with highest privileges,
/// so no permission prompt appears, and never twice at once.
/// </summary>
public static class AutoScanTaskDefinition
{
    #region Constants
    public const string FolderPath = @"\Bastion Tweaker";
    public const string SignInTaskName = "Scan at sign-in";
    public const string WeeklyTaskName = "Weekly scan";
    public const string GameWatchTaskName = "Game sessions";
    public const string SignInArguments = BackgroundCommandLine.SignIn;
    public const string WeeklyArguments = BackgroundCommandLine.Weekly;
    public const string GameWatchArguments = BackgroundCommandLine.GameWatch;
    private const string AdministratorsSid = "S-1-5-32-544";
    #endregion

    #region Static Methods
    public static string TaskName(AutoScanTrigger trigger)
    {
        return trigger switch
        {
            AutoScanTrigger.SignIn => SignInTaskName,
            AutoScanTrigger.GameWatch => GameWatchTaskName,
            _ => WeeklyTaskName
        };
    }

    public static string Arguments(AutoScanTrigger trigger)
    {
        return trigger switch
        {
            AutoScanTrigger.SignIn => SignInArguments,
            AutoScanTrigger.GameWatch => GameWatchArguments,
            _ => WeeklyArguments
        };
    }

    /// <summary>
    /// The task for the trigger, starting the agent in <paramref name="installedFolder"/>,
    /// which callers take only from <see cref="InstallLocation.InstalledFolder"/>.
    /// </summary>
    public static string Build(AutoScanTrigger trigger, string installedFolder)
    {
        string agent = SecurityElement.Escape(Path.Join(installedFolder, InstallLocation.BackgroundFileName));
        string folder = SecurityElement.Escape(installedFolder);
        string triggerXml = trigger switch
        {
            AutoScanTrigger.SignIn => "<LogonTrigger><Enabled>true</Enabled><Delay>PT1M</Delay></LogonTrigger>",
            AutoScanTrigger.GameWatch => "<LogonTrigger><Enabled>true</Enabled></LogonTrigger>",
            _ => "<CalendarTrigger><StartBoundary>2026-01-04T10:00:00</StartBoundary><Enabled>true</Enabled><ScheduleByWeek><DaysOfWeek><Sunday /></DaysOfWeek><WeeksInterval>1</WeeksInterval></ScheduleByWeek></CalendarTrigger>"
        };
        bool watcher = trigger == AutoScanTrigger.GameWatch;
        // The game session watcher waits for the whole sign-in, at normal priority so putting
        // programs back is never delayed; the scans stop after two hours, at low priority.
        string timeLimit = watcher ? "PT0S" : "PT2H";
        string priority = watcher ? "5" : "7";
        string description = watcher
            ? "Holds back busy background programs while a game is in front and puts them back afterwards."
            : "Scans for space Bastion Tweaker can clean, shows what it found and shows your reminders.";

        return $"""
            <?xml version="1.0" encoding="UTF-16"?>
            <Task version="1.2" xmlns="http://schemas.microsoft.com/windows/2004/02/mit/task">
              <RegistrationInfo>
                <Author>Bastion Tweaker</Author>
                <Description>{description}</Description>
              </RegistrationInfo>
              <Triggers>{triggerXml}</Triggers>
              <Principals>
                <Principal id="Administrators">
                  <GroupId>{AdministratorsSid}</GroupId>
                  <RunLevel>HighestAvailable</RunLevel>
                </Principal>
              </Principals>
              <Settings>
                <MultipleInstancesPolicy>IgnoreNew</MultipleInstancesPolicy>
                <DisallowStartIfOnBatteries>false</DisallowStartIfOnBatteries>
                <StopIfGoingOnBatteries>false</StopIfGoingOnBatteries>
                <StartWhenAvailable>true</StartWhenAvailable>
                <RunOnlyIfNetworkAvailable>false</RunOnlyIfNetworkAvailable>
                <AllowStartOnDemand>true</AllowStartOnDemand>
                <Enabled>true</Enabled>
                <Hidden>false</Hidden>
                <ExecutionTimeLimit>{timeLimit}</ExecutionTimeLimit>
                <Priority>{priority}</Priority>
              </Settings>
              <Actions Context="Administrators">
                <Exec>
                  <Command>"{agent}"</Command>
                  <Arguments>{Arguments(trigger)}</Arguments>
                  <WorkingDirectory>{folder}</WorkingDirectory>
                </Exec>
              </Actions>
            </Task>
            """;
    }
    #endregion
}
