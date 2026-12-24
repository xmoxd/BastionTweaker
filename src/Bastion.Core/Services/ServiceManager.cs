using Bastion.Core.Enums;
using Bastion.Core.Interfaces;
using Bastion.Core.Models;

namespace Bastion.Core.Services;

/// <summary>
/// Reads services and changes third-party ones: their start type, and starting or
/// stopping them. Windows services are never changed. A service is not turned off or
/// stopped while a running service depends on it; the outcome names that service.
/// Every change is journaled with how the service was before, so it can be undone.
///
/// Flow: read the service again by name; refuse Windows services; check the change is
/// needed and allowed; make it; journal it.
/// </summary>
public sealed class ServiceManager
{
    #region Fields
    private readonly IServiceSource source;
    private readonly IServiceController controller;
    private readonly IServiceJournal journal;
    private readonly TimeProvider timeProvider;
    #endregion

    public ServiceManager(IServiceSource source, IServiceController controller, IServiceJournal journal, TimeProvider timeProvider)
    {
        this.source = source;
        this.controller = controller;
        this.journal = journal;
        this.timeProvider = timeProvider;
    }

    #region Public Methods
    /// <summary>
    /// Every service, sorted by display name.
    /// </summary>
    public IReadOnlyList<ServiceInfo> ReadAll()
    {
        return source.ReadAll()
            .OrderBy(service => service.DisplayName, StringComparer.CurrentCultureIgnoreCase)
            .ToList();
    }

    public IReadOnlyList<ServiceChange> ReadChanges()
    {
        return journal.ReadAll();
    }

    public Task<ServiceChangeOutcome> SetStartTypeAsync(string serviceName, ServiceStartType startType, CancellationToken cancellationToken)
    {
        return Task.Run(() => SetStartType(serviceName, startType, null), cancellationToken);
    }

    public Task<ServiceChangeOutcome> StartAsync(string serviceName, CancellationToken cancellationToken)
    {
        return StartAsync(serviceName, null, cancellationToken);
    }

    public Task<ServiceChangeOutcome> StopAsync(string serviceName, CancellationToken cancellationToken)
    {
        return StopAsync(serviceName, null, cancellationToken);
    }

    /// <summary>
    /// Puts the service of a journaled change back as it was before that change.
    /// </summary>
    public Task<ServiceChangeOutcome> UndoAsync(string changeId, CancellationToken cancellationToken)
    {
        ServiceChange? change = journal.ReadAll().FirstOrDefault(entry => string.Equals(entry.Id, changeId, StringComparison.Ordinal));

        if (change == null)
            return Task.FromResult(new ServiceChangeOutcome(ServiceChangeResult.NotFound, null));

        // The record names the service and its previous state only. The service itself is
        // read from the machine again below, and a previous state outside the known values
        // is never written back.
        if (!Enum.IsDefined(change.Kind) || !Enum.IsDefined(change.WasStartType))
            return Task.FromResult(new ServiceChangeOutcome(ServiceChangeResult.Failed, null));

        return change.Kind switch
        {
            ServiceChangeKind.StartType => Task.Run(() => SetStartType(change.ServiceName, change.WasStartType, change.Id), cancellationToken),
            ServiceChangeKind.Start => StopAsync(change.ServiceName, change.Id, cancellationToken),
            _ => StartAsync(change.ServiceName, change.Id, cancellationToken)
        };
    }
    #endregion

    #region Private Methods
    private ServiceChangeOutcome SetStartType(string serviceName, ServiceStartType startType, string? revertsChangeId)
    {
        IReadOnlyList<ServiceInfo> services = source.ReadAll();
        ServiceInfo? service = Find(services, serviceName);
        ServiceChangeOutcome? refusal = Check(service, services, startType == ServiceStartType.Disabled);

        if (refusal != null)
            return refusal;

        if (service!.StartType == startType)
            return new ServiceChangeOutcome(ServiceChangeResult.Unchanged, null);

        try
        {
            controller.SetStartType(service.Name, startType);
        }
        catch (InvalidOperationException exception)
        {
            return new ServiceChangeOutcome(ServiceChangeResult.Failed, exception.Message);
        }

        bool isRunning = service.State != ServiceState.Stopped;
        Write(service, ServiceChangeKind.StartType, startType, isRunning, revertsChangeId);
        return new ServiceChangeOutcome(ServiceChangeResult.Changed, null);
    }

    private async Task<ServiceChangeOutcome> StartAsync(string serviceName, string? revertsChangeId, CancellationToken cancellationToken)
    {
        IReadOnlyList<ServiceInfo> services = source.ReadAll();
        ServiceInfo? service = Find(services, serviceName);
        ServiceChangeOutcome? refusal = Check(service, services, false);

        if (refusal != null)
            return refusal;

        if (service!.State == ServiceState.Running)
            return new ServiceChangeOutcome(ServiceChangeResult.Unchanged, null);

        if (service.StartType == ServiceStartType.Disabled)
            return new ServiceChangeOutcome(ServiceChangeResult.TurnedOff, null);

        try
        {
            await controller.StartAsync(service.Name, cancellationToken);
        }
        catch (InvalidOperationException exception)
        {
            return new ServiceChangeOutcome(ServiceChangeResult.Failed, exception.Message);
        }

        Write(service, ServiceChangeKind.Start, service.StartType, true, revertsChangeId);
        return new ServiceChangeOutcome(ServiceChangeResult.Changed, null);
    }

    private async Task<ServiceChangeOutcome> StopAsync(string serviceName, string? revertsChangeId, CancellationToken cancellationToken)
    {
        IReadOnlyList<ServiceInfo> services = source.ReadAll();
        ServiceInfo? service = Find(services, serviceName);
        ServiceChangeOutcome? refusal = Check(service, services, true);

        if (refusal != null)
            return refusal;

        if (service!.State == ServiceState.Stopped)
            return new ServiceChangeOutcome(ServiceChangeResult.Unchanged, null);

        try
        {
            await controller.StopAsync(service.Name, cancellationToken);
        }
        catch (InvalidOperationException exception)
        {
            return new ServiceChangeOutcome(ServiceChangeResult.Failed, exception.Message);
        }

        Write(service, ServiceChangeKind.Stop, service.StartType, false, revertsChangeId);
        return new ServiceChangeOutcome(ServiceChangeResult.Changed, null);
    }

    private void Write(ServiceInfo service, ServiceChangeKind kind, ServiceStartType startType, bool isRunning, string? revertsChangeId)
    {
        journal.Write(new ServiceChange
        {
            Id = Guid.NewGuid().ToString("N"),
            ServiceName = service.Name,
            DisplayName = service.DisplayName,
            Kind = kind,
            WasStartType = service.StartType,
            StartType = startType,
            WasRunning = service.State != ServiceState.Stopped,
            IsRunning = isRunning,
            ChangedAt = timeProvider.GetUtcNow(),
            RevertsChangeId = revertsChangeId
        });
    }
    #endregion

    #region Static Methods
    private static ServiceInfo? Find(IReadOnlyList<ServiceInfo> services, string serviceName)
    {
        return services.FirstOrDefault(service => string.Equals(service.Name, serviceName, StringComparison.OrdinalIgnoreCase));
    }

    /// <summary>
    /// Why the change may not be made, or null when it may. Turning off and stopping also
    /// need no running service to depend on this one.
    /// </summary>
    private static ServiceChangeOutcome? Check(ServiceInfo? service, IReadOnlyList<ServiceInfo> services, bool turnsOff)
    {
        if (service == null)
            return new ServiceChangeOutcome(ServiceChangeResult.NotFound, null);

        if (service.IsWindowsService)
            return new ServiceChangeOutcome(ServiceChangeResult.WindowsService, null);

        if (!turnsOff)
            return null;

        ServiceInfo? dependent = RecommendationEngine.FindRunningDependent(service, services);

        if (dependent != null)
            return new ServiceChangeOutcome(ServiceChangeResult.NeededByRunningService, dependent.DisplayName);

        return null;
    }
    #endregion
}
