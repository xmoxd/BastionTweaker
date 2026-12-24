using Bastion.Core.Enums;

namespace Bastion.Core.Interfaces;

/// <summary>
/// Changes a service. Every method throws <see cref="InvalidOperationException"/> with
/// Windows' reason when the change does not happen.
/// </summary>
public interface IServiceController
{
    public void SetStartType(string serviceName, ServiceStartType startType);

    /// <summary>
    /// Starts the service and waits until it runs.
    /// </summary>
    public Task StartAsync(string serviceName, CancellationToken cancellationToken);

    /// <summary>
    /// Stops the service and waits until it has stopped.
    /// </summary>
    public Task StopAsync(string serviceName, CancellationToken cancellationToken);
}
