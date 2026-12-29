using System.Runtime.InteropServices;
using System.Security.Principal;
using Bastion.Core.Interfaces;

namespace Bastion.Windows.AutoScan;

/// <summary>
/// Start when I sign in, as a task in the Task Scheduler's \Bastion Tweaker folder beside
/// the automatic scans (see <see cref="SignInStartTaskDefinition"/>). It is created only
/// while this process runs from the installed folder, so the task can never start a
/// program from a folder a normal process can write to.
/// </summary>
public sealed class WindowsSignInStart : ISignInStart
{
    #region Constants
    private const string ProgId = "Schedule.Service";
    private const string RootFolder = @"\";
    private const int CreateOrUpdate = 6;
    private const int InteractiveToken = 3;
    private const string RefusedMessage = "Start when I sign in can only be turned on from the installed copy of Bastion Tweaker.";
    #endregion

    #region Fields
    private readonly IInstallLocation installLocation;
    #endregion

    public WindowsSignInStart(IInstallLocation installLocation)
    {
        this.installLocation = installLocation;
    }

    #region Public Methods
    public bool CanChange()
    {
        return installLocation.IsRunningInstalled();
    }

    public bool IsOn()
    {
        try
        {
            dynamic folder = Connect().GetFolder(AutoScanTaskDefinition.FolderPath);
            dynamic task = folder.GetTask(TaskName());
            return task != null;
        }
        catch (COMException)
        {
            return false;
        }
        catch (FileNotFoundException)
        {
            return false;
        }
    }

    public void TurnOn()
    {
        if (!installLocation.IsRunningInstalled())
            throw new InvalidOperationException(RefusedMessage);

        string sid = WindowsIdentity.GetCurrent().User?.Value ?? throw new InvalidOperationException("The account signed in to Windows could not be read.");

        try
        {
            dynamic service = Connect();
            dynamic folder = OpenOrCreateFolder(service);
            folder.RegisterTask(TaskName(), SignInStartTaskDefinition.Build(sid, installLocation.InstalledFolder), CreateOrUpdate, null, null, InteractiveToken, null);
        }
        catch (COMException exception)
        {
            throw new InvalidOperationException($"The sign-in task could not be created: {exception.Message}", exception);
        }
    }

    public void TurnOff()
    {
        try
        {
            dynamic folder = Connect().GetFolder(AutoScanTaskDefinition.FolderPath);
            folder.DeleteTask(TaskName(), 0);
        }
        catch (COMException)
        {
            // Not there, so nothing to remove.
        }
        catch (FileNotFoundException)
        {
            // As above.
        }
    }

    public void RemoveForEveryone()
    {
        try
        {
            dynamic folder = Connect().GetFolder(AutoScanTaskDefinition.FolderPath);
            List<string> names = [];

            dynamic tasks = folder.GetTasks(0);
            int count = tasks.Count;

            // A Task Scheduler collection counts from 1.
            for (int i = 1; i <= count; i++)
            {
                string name = tasks.Item(i).Name;

                if (name.StartsWith(SignInStartTaskDefinition.TaskNamePrefix, StringComparison.OrdinalIgnoreCase))
                    names.Add(name);
            }

            foreach (string name in names)
                folder.DeleteTask(name, 0);
        }
        catch (COMException)
        {
            // No folder, so nothing to remove.
        }
        catch (FileNotFoundException)
        {
            // As above.
        }
    }
    #endregion

    #region Static Methods
    private static string TaskName()
    {
        return SignInStartTaskDefinition.TaskName(Environment.UserName);
    }

    private static dynamic Connect()
    {
        Type type = Type.GetTypeFromProgID(ProgId, true)!;
        dynamic service = Activator.CreateInstance(type)!;
        service.Connect();
        return service;
    }

    private static dynamic OpenOrCreateFolder(dynamic service)
    {
        try
        {
            return service.GetFolder(AutoScanTaskDefinition.FolderPath);
        }
        catch (FileNotFoundException)
        {
            return service.GetFolder(RootFolder).CreateFolder(AutoScanTaskDefinition.FolderPath.TrimStart('\\'), null);
        }
        catch (COMException)
        {
            return service.GetFolder(RootFolder).CreateFolder(AutoScanTaskDefinition.FolderPath.TrimStart('\\'), null);
        }
    }
    #endregion
}
