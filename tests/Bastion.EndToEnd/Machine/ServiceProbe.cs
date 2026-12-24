using System.ServiceProcess;

namespace Bastion.EndToEnd.Machine;

/// <summary>
/// Installs, reads and removes Windows services with the tools Windows ships, so what the
/// app shows is compared with what the Service Control Manager reports.
/// </summary>
public static class ServiceProbe
{
    #region Constants
    private const string ScTool = "sc.exe";
    private static readonly TimeSpan StateLimit = TimeSpan.FromSeconds(60);
    #endregion

    #region Static Methods
    public static bool Exists(string name)
    {
        return ServiceController.GetServices().Any(service => string.Equals(service.ServiceName, name, StringComparison.OrdinalIgnoreCase));
    }

    public static ServiceStartMode StartType(string name)
    {
        using ServiceController service = new ServiceController(name);
        return service.StartType;
    }

    /// <summary>
    /// "Automatic (delayed start)" is a separate setting next to the start type.
    /// </summary>
    public static bool IsDelayedStart(string name)
    {
        object? value = RegistryProbe.Read(Microsoft.Win32.RegistryHive.LocalMachine, $@"SYSTEM\CurrentControlSet\Services\{name}", "DelayedAutostart");
        return value is int delayed && delayed == 1;
    }

    public static ServiceControllerStatus Status(string name)
    {
        using ServiceController service = new ServiceController(name);
        return service.Status;
    }

    public static void Install(string name, string displayName, string binaryPath, string start, string? dependsOn)
    {
        List<string> arguments = ["create", name, "binPath=", binaryPath, "DisplayName=", displayName, "start=", start, "type=", "own"];

        if (dependsOn != null)
        {
            arguments.Add("depend=");
            arguments.Add(dependsOn);
        }

        Shell.Require(ScTool, [.. arguments]);
    }

    public static void Start(string name)
    {
        using ServiceController service = new ServiceController(name);

        if (service.Status != ServiceControllerStatus.Running)
        {
            service.Start();
            service.WaitForStatus(ServiceControllerStatus.Running, StateLimit);
        }
    }

    public static void Stop(string name)
    {
        using ServiceController service = new ServiceController(name);

        if (service.Status != ServiceControllerStatus.Stopped)
        {
            // The service keeps these and uses them again when it stops, so they are not
            // disposed here.
            foreach (ServiceController dependent in service.DependentServices)
            {
                if (dependent.Status != ServiceControllerStatus.Stopped)
                {
                    dependent.Stop();
                    dependent.WaitForStatus(ServiceControllerStatus.Stopped, StateLimit);
                }
            }

            service.Stop();
            service.WaitForStatus(ServiceControllerStatus.Stopped, StateLimit);
        }
    }

    public static void Remove(string name)
    {
        if (!Exists(name))
            return;

        Stop(name);
        Shell.Run(ScTool, "delete", name);
    }

    public static void SetStartType(string name, string start)
    {
        Shell.Require(ScTool, "config", name, "start=", start);
    }

    public static void WaitForStatus(string name, ServiceControllerStatus status)
    {
        using ServiceController service = new ServiceController(name);
        service.WaitForStatus(status, StateLimit);
    }
    #endregion
}
