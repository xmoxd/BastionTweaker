using System.Runtime.InteropServices;
using System.Security.Principal;
using Bastion.Core.Enums;
using Bastion.Core.Interfaces;
using Bastion.Core.Models;

namespace Bastion.Windows.Startup;

/// <summary>
/// Reads the Task Scheduler through its scripting interface (Schedule.Service).
///
/// A task is listed when its first action runs a program and it has a trigger that is
/// on. It is a sign-in task when a trigger starts it at sign-in, for everyone or for this
/// user; otherwise it runs in the background, on its first trigger's schedule. Sign-in
/// triggers for other accounts don't count. Windows' own tasks under \Microsoft\Windows
/// are left out. A task that runs with the highest rights or as
/// another account needs administrator rights to change.
/// </summary>
public sealed class WindowsScheduledTaskService : IScheduledTaskService
{
    #region Constants
    private const string ProgId = "Schedule.Service";
    private const string RootFolder = "\\";
    private const string WindowsFolder = @"\Microsoft\Windows";
    private const int IncludeHidden = 1;
    private const int EventTrigger = 0;
    private const int OnceTrigger = 1;
    private const int DailyTrigger = 2;
    private const int WeeklyTrigger = 3;
    private const int MonthlyTrigger = 4;
    private const int MonthlyDayOfWeekTrigger = 5;
    private const int IdleTrigger = 6;
    private const int StartupTrigger = 8;
    private const int SignInTrigger = 9;
    private const int RunProgramAction = 0;
    private const int HighestRunLevel = 1;
    #endregion

    #region Fields
    private readonly IDesktopUser desktopUser;
    #endregion

    public WindowsScheduledTaskService(IDesktopUser desktopUser)
    {
        this.desktopUser = desktopUser;
    }

    #region Public Methods
    public IReadOnlyList<ScheduledTaskInfo> GetTasks()
    {
        List<ScheduledTaskInfo> tasks = [];
        CurrentUser user = CurrentUser.Get(desktopUser.Find());

        try
        {
            dynamic service = Connect();
            AddTasks(service.GetFolder(RootFolder), tasks, user);
        }
        catch (COMException)
        {
            // The Task Scheduler is unavailable; there is nothing to list.
        }

        return tasks;
    }

    public bool? IsTaskEnabled(string taskPath)
    {
        try
        {
            dynamic service = Connect();
            dynamic task = service.GetFolder(RootFolder).GetTask(taskPath);
            return (bool)task.Enabled;
        }
        catch (COMException)
        {
            return null;
        }
    }

    public void SetEnabled(string taskPath, bool enabled)
    {
        try
        {
            dynamic service = Connect();
            dynamic task = service.GetFolder(RootFolder).GetTask(taskPath);
            task.Enabled = enabled;
        }
        catch (COMException exception)
        {
            throw new InvalidOperationException($"The task '{taskPath}' could not be changed: {exception.Message}", exception);
        }
    }
    #endregion

    #region Static Methods
    private static dynamic Connect()
    {
        Type type = Type.GetTypeFromProgID(ProgId, true)!;
        dynamic service = Activator.CreateInstance(type)!;
        service.Connect();
        return service;
    }

    private static void AddTasks(dynamic folder, List<ScheduledTaskInfo> tasks, CurrentUser user)
    {
        string folderPath = folder.Path;

        if (folderPath.StartsWith(WindowsFolder, StringComparison.OrdinalIgnoreCase))
            return;

        dynamic registered = folder.GetTasks(IncludeHidden);
        int taskCount = registered.Count;

        for (int index = 1; index <= taskCount; index++)
        {
            ScheduledTaskInfo? task = TryRead(registered[index], user);

            if (task != null)
                tasks.Add(task);
        }

        dynamic subfolders = folder.GetFolders(0);
        int folderCount = subfolders.Count;

        for (int index = 1; index <= folderCount; index++)
            AddTasks(subfolders[index], tasks, user);
    }

    private static ScheduledTaskInfo? TryRead(dynamic task, CurrentUser user)
    {
        try
        {
            dynamic definition = task.Definition;

            TaskSchedule? schedule = ScheduleOf(definition.Triggers, user);

            if (schedule == null)
                return null;

            dynamic actions = definition.Actions;

            if (actions.Count < 1)
                return null;

            dynamic action = actions[1];

            if ((int)action.Type != RunProgramAction)
                return null;

            string program = ((string?)action.Path ?? string.Empty).Trim().Trim('"');

            if (program.Length == 0)
                return null;

            string arguments = (string?)action.Arguments ?? string.Empty;
            string quoted = program.Contains(' ', StringComparison.Ordinal) ? $"\"{program}\"" : program;
            string command = arguments.Length > 0 ? $"{quoted} {arguments}" : quoted;
            dynamic principal = definition.Principal;
            string? runAs = principal.UserId;

            return new ScheduledTaskInfo
            {
                Path = task.Path,
                Name = task.Name,
                Command = command,
                ExecutablePath = Environment.ExpandEnvironmentVariables(program),
                Author = definition.RegistrationInfo.Author,
                IsEnabled = task.Enabled,
                NeedsAdministrator = (int)principal.RunLevel == HighestRunLevel || !user.Matches(runAs),
                Schedule = schedule.Value
            };
        }
        catch (COMException)
        {
            return null;
        }
        catch (UnauthorizedAccessException)
        {
            return null;
        }
    }

    /// <summary>
    /// SignIn when a trigger that is on starts the task at this user's sign-in; otherwise
    /// the schedule of the first trigger that is on; null when no trigger is on.
    /// </summary>
    private static TaskSchedule? ScheduleOf(dynamic triggers, CurrentUser user)
    {
        int count = triggers.Count;
        TaskSchedule? first = null;

        for (int index = 1; index <= count; index++)
        {
            dynamic trigger = triggers[index];

            if (!(bool)trigger.Enabled)
                continue;

            int type = (int)trigger.Type;

            if (type == SignInTrigger)
            {
                if (user.Matches((string?)trigger.UserId))
                    return TaskSchedule.SignIn;

                continue;
            }

            first ??= type switch
            {
                StartupTrigger => TaskSchedule.Startup,
                DailyTrigger => TaskSchedule.Daily,
                WeeklyTrigger => TaskSchedule.Weekly,
                MonthlyTrigger or MonthlyDayOfWeekTrigger => TaskSchedule.Monthly,
                OnceTrigger => TaskSchedule.Once,
                IdleTrigger => TaskSchedule.Idle,
                EventTrigger => TaskSchedule.Event,
                _ => TaskSchedule.Other
            };
        }

        return first;
    }
    #endregion

    /// <summary>
    /// The account signed in to the desktop, matched by name, DOMAIN\name or SID. No
    /// account means everyone, which also matches.
    /// </summary>
    private sealed class CurrentUser
    {
        #region Fields
        private readonly string name;
        private readonly string? sid;
        #endregion

        private CurrentUser(string name, string? sid)
        {
            this.name = name;
            this.sid = sid;
        }

        #region Public Methods
        public bool Matches(string? account)
        {
            if (string.IsNullOrWhiteSpace(account))
                return true;

            if (sid != null && string.Equals(account, sid, StringComparison.OrdinalIgnoreCase))
                return true;

            int separator = account.LastIndexOf('\\');
            string accountName = separator >= 0 ? account[(separator + 1)..] : account;
            return string.Equals(accountName, name, StringComparison.OrdinalIgnoreCase);
        }
        #endregion

        #region Static Methods
        public static CurrentUser Get(DesktopAccount? account)
        {
            if (account != null)
            {
                int separator = account.Name.LastIndexOf('\\');
                return new CurrentUser(separator >= 0 ? account.Name[(separator + 1)..] : account.Name, account.Sid);
            }

            using WindowsIdentity identity = WindowsIdentity.GetCurrent();
            return new CurrentUser(Environment.UserName, identity.User?.Value);
        }
        #endregion
    }
}
