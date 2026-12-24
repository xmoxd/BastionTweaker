using System.Management;
using System.Runtime.InteropServices;
using Bastion.Core.Enums;
using Bastion.Core.Interfaces;
using Bastion.Core.Models;
using Bastion.Core.Services;
using Microsoft.Win32;

namespace Bastion.Windows.Services;

/// <summary>
/// Lists services from WMI's Win32_Service, with each service's dependencies from its
/// DependOnService registry value, and its publisher from its program's version resource.
/// A service is a Windows service when its program is Microsoft's and sits in the Windows
/// folder; services Microsoft ships elsewhere, such as Edge's updater, count as installed
/// by apps.
/// </summary>
public sealed class WindowsServiceSource : IServiceSource
{
    #region Constants
    private const string ServiceQuery = "SELECT Name, DisplayName, Description, PathName, StartMode, State FROM Win32_Service";
    private const string ServicesKeyPath = @"SYSTEM\CurrentControlSet\Services";
    private const string DependOnServiceValue = "DependOnService";
    private const string MicrosoftPublisher = "Microsoft";
    private const string RunningState = "Running";
    private const string StoppedState = "Stopped";
    private const string AutomaticMode = "Auto";
    private const string DisabledMode = "Disabled";
    #endregion

    #region Fields
    private readonly IFileDescriber describer;
    private readonly string windowsFolder;
    #endregion

    public WindowsServiceSource(IFileDescriber describer)
    {
        this.describer = describer;
        windowsFolder = Environment.GetFolderPath(Environment.SpecialFolder.Windows);
    }

    #region Public Methods
    public IReadOnlyList<ServiceInfo> ReadAll()
    {
        List<ServiceInfo> services = [];
        Dictionary<string, FileDescription?> descriptions = new Dictionary<string, FileDescription?>(StringComparer.OrdinalIgnoreCase);

        try
        {
            using ManagementObjectSearcher searcher = new ManagementObjectSearcher(ServiceQuery);
            using ManagementObjectCollection results = searcher.Get();

            foreach (ManagementBaseObject result in results)
            {
                using (result)
                {
                    ServiceInfo? service = Read(result, descriptions);

                    if (service != null)
                        services.Add(service);
                }
            }
        }
        catch (Exception exception) when (exception is ManagementException || exception is COMException || exception is UnauthorizedAccessException)
        {
            throw new InvalidOperationException($"Windows did not list its services: {exception.Message}", exception);
        }

        return AddDependents(services);
    }
    #endregion

    #region Private Methods
    private ServiceInfo? Read(ManagementBaseObject result, Dictionary<string, FileDescription?> descriptions)
    {
        if (result["Name"] is not string name || string.IsNullOrWhiteSpace(name))
            return null;

        string? executable = StartupCommandLine.GetExecutablePath(result["PathName"] as string ?? string.Empty);
        FileDescription? description = null;

        if (executable != null && !descriptions.TryGetValue(executable, out description))
        {
            description = describer.Describe(executable);
            descriptions[executable] = description;
        }

        string? publisher = description?.CompanyName?.Trim();

        return new ServiceInfo
        {
            Name = name,
            DisplayName = result["DisplayName"] as string ?? name,
            Description = result["Description"] as string,
            Publisher = string.IsNullOrWhiteSpace(publisher) ? null : publisher,
            ExecutablePath = executable,
            StartType = ToStartType(result["StartMode"] as string),
            State = ToState(result["State"] as string),
            IsWindowsService = IsWindows(executable, publisher),
            DependsOn = ReadDependencies(name)
        };
    }

    private bool IsWindows(string? executable, string? publisher)
    {
        if (executable == null || publisher == null)
            return false;

        string folder = windowsFolder.TrimEnd(Path.DirectorySeparatorChar) + Path.DirectorySeparatorChar;
        return executable.StartsWith(folder, StringComparison.OrdinalIgnoreCase) && publisher.StartsWith(MicrosoftPublisher, StringComparison.OrdinalIgnoreCase);
    }
    #endregion

    #region Static Methods
    private static List<ServiceInfo> AddDependents(List<ServiceInfo> services)
    {
        Dictionary<string, List<string>> dependents = new Dictionary<string, List<string>>(StringComparer.OrdinalIgnoreCase);

        foreach (ServiceInfo service in services)
        {
            foreach (string dependency in service.DependsOn)
            {
                if (!dependents.TryGetValue(dependency, out List<string>? names))
                {
                    names = [];
                    dependents[dependency] = names;
                }

                names.Add(service.Name);
            }
        }

        return services
            .Select(service => dependents.TryGetValue(service.Name, out List<string>? names) ? service with { Dependents = names } : service)
            .ToList();
    }

    private static List<string> ReadDependencies(string serviceName)
    {
        try
        {
            using RegistryKey? key = Registry.LocalMachine.OpenSubKey($@"{ServicesKeyPath}\{serviceName}");

            if (key?.GetValue(DependOnServiceValue) is string[] names)
                return names.Where(dependency => !string.IsNullOrWhiteSpace(dependency)).ToList();
        }
        catch (Exception exception) when (exception is IOException || exception is UnauthorizedAccessException || exception is System.Security.SecurityException)
        {
        }

        return [];
    }

    private static ServiceStartType ToStartType(string? mode)
    {
        if (string.Equals(mode, AutomaticMode, StringComparison.OrdinalIgnoreCase))
            return ServiceStartType.Automatic;

        if (string.Equals(mode, DisabledMode, StringComparison.OrdinalIgnoreCase))
            return ServiceStartType.Disabled;

        return ServiceStartType.Manual;
    }

    private static ServiceState ToState(string? state)
    {
        if (string.Equals(state, RunningState, StringComparison.OrdinalIgnoreCase))
            return ServiceState.Running;

        if (string.Equals(state, StoppedState, StringComparison.OrdinalIgnoreCase))
            return ServiceState.Stopped;

        return ServiceState.Changing;
    }
    #endregion
}
