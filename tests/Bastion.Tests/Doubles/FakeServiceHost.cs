using Bastion.Core.Enums;
using Bastion.Core.Interfaces;
using Bastion.Core.Models;

namespace Bastion.Tests.Doubles;

/// <summary>
/// A machine's services in memory: it lists them and changes them as Windows would, and
/// records every change it was asked to make. A service named in FailingServices refuses
/// every change with Windows' reason.
/// </summary>
public sealed class FakeServiceHost : IServiceSource, IServiceController
{
    #region Constants
    public const string RefusalMessage = "Access was denied.";
    #endregion

    #region Fields
    private readonly Dictionary<string, ServiceInfo> services;
    #endregion

    #region Properties
    public List<string> Calls { get; } = [];

    public HashSet<string> FailingServices { get; } = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
    #endregion

    public FakeServiceHost(params ServiceInfo[] services)
    {
        this.services = services.ToDictionary(service => service.Name, StringComparer.OrdinalIgnoreCase);
    }

    #region Public Methods
    public ServiceInfo this[string name]
    {
        get
        {
            return services[name];
        }
    }

    public IReadOnlyList<ServiceInfo> ReadAll()
    {
        return services.Values.ToList();
    }

    public void SetStartType(string serviceName, ServiceStartType startType)
    {
        Refuse(serviceName);
        Calls.Add($"{serviceName} start type {startType}");
        services[serviceName] = services[serviceName] with { StartType = startType };
    }

    public Task StartAsync(string serviceName, CancellationToken cancellationToken)
    {
        Refuse(serviceName);
        Calls.Add($"{serviceName} start");
        services[serviceName] = services[serviceName] with { State = ServiceState.Running };
        return Task.CompletedTask;
    }

    public Task StopAsync(string serviceName, CancellationToken cancellationToken)
    {
        Refuse(serviceName);
        Calls.Add($"{serviceName} stop");
        services[serviceName] = services[serviceName] with { State = ServiceState.Stopped };
        return Task.CompletedTask;
    }
    #endregion

    #region Private Methods
    private void Refuse(string serviceName)
    {
        if (FailingServices.Contains(serviceName))
            throw new InvalidOperationException(RefusalMessage);
    }
    #endregion
}
