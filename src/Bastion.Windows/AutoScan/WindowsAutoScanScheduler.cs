using System.Runtime.InteropServices;
using Bastion.Core.Enums;
using Bastion.Core.Interfaces;

namespace Bastion.Windows.AutoScan;

/// <summary>
/// Creates and removes the automatic scan tasks in the Task Scheduler's \Bastion Tweaker
/// folder. The tasks start only the agent in the installed folder (see
/// <see cref="AutoScanTaskDefinition"/>), and are created only while this process runs
/// from that folder.
/// </summary>
public sealed class WindowsAutoScanScheduler : IAutoScanScheduler
{
    #region Constants
    private const string ProgId = "Schedule.Service";
    private const string RootFolder = @"\";
    private const int CreateOrUpdate = 6;
    private const int LogonGroup = 4;
    private const string RefusedMessage = "Automatic scans can only be scheduled from the installed copy of Bastion Tweaker.";
    #endregion

    #region Fields
    private readonly IInstallLocation installLocation;
    #endregion

    public WindowsAutoScanScheduler(IInstallLocation installLocation)
    {
        this.installLocation = installLocation;
    }

    #region Public Methods
    public bool IsRegistered(AutoScanTrigger trigger)
    {
        try
        {
            dynamic folder = Connect().GetFolder(AutoScanTaskDefinition.FolderPath);
            dynamic task = folder.GetTask(AutoScanTaskDefinition.TaskName(trigger));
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

    public void Register(AutoScanTrigger trigger)
    {
        // Checked here as well as by the caller: the task must never start a program from
        // a folder a normal process can write to.
        if (!installLocation.IsRunningInstalled())
            throw new InvalidOperationException(RefusedMessage);

        try
        {
            dynamic service = Connect();
            dynamic folder = OpenOrCreateFolder(service);
            string xml = AutoScanTaskDefinition.Build(trigger, installLocation.InstalledFolder);
            folder.RegisterTask(AutoScanTaskDefinition.TaskName(trigger), xml, CreateOrUpdate, null, null, LogonGroup, null);
        }
        catch (COMException exception)
        {
            throw new InvalidOperationException($"The automatic scan task could not be created: {exception.Message}", exception);
        }
    }

    public void Remove(AutoScanTrigger trigger)
    {
        try
        {
            dynamic service = Connect();
            dynamic folder = service.GetFolder(AutoScanTaskDefinition.FolderPath);
            folder.DeleteTask(AutoScanTaskDefinition.TaskName(trigger), 0);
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

    public void RunNow(AutoScanTrigger trigger)
    {
        try
        {
            dynamic folder = Connect().GetFolder(AutoScanTaskDefinition.FolderPath);
            dynamic task = folder.GetTask(AutoScanTaskDefinition.TaskName(trigger));
            task.Run(null);
        }
        catch (COMException exception)
        {
            throw new InvalidOperationException($"The task could not be started: {exception.Message}", exception);
        }
        catch (FileNotFoundException exception)
        {
            throw new InvalidOperationException("The task is not registered.", exception);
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
