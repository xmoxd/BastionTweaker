using Bastion.Core.Enums;
using Bastion.Core.Interfaces;
using Bastion.Core.Models;

namespace Bastion.App.SampleData;

/// <summary>
/// The fictional PC's services, from Windows and from other companies, started, stopped
/// and changed in memory.
/// </summary>
public sealed class SampleServiceHost : IServiceSource, IServiceController
{
    #region Fields
    private readonly Lock gate = new Lock();
    private readonly List<ServiceInfo> services =
    [
        Service("ContosoUpdate", "Contoso Update Service", "Keeps Contoso apps up to date.", "Contoso Ltd.", @"C:\Program Files\Contoso\Updater\cupdsvc.exe", ServiceStartType.Automatic, ServiceState.Running),
        Service("FabrikamSync", "Fabrikam Cloud Drive Sync", "Syncs files with Fabrikam Cloud Drive.", "Fabrikam, Inc.", @"C:\Program Files\Fabrikam\Drive\fsync.exe", ServiceStartType.Automatic, ServiceState.Running),
        Service("FabrikamAudio", "Fabrikam Audio Service", "Runs the Fabrikam audio console.", "Fabrikam, Inc.", @"C:\Program Files\Fabrikam\Audio\fabaudiosvc.exe", ServiceStartType.Automatic, ServiceState.Running),
        Service("NorthwindLicensing", "Northwind Licensing", "Checks licenses for Northwind apps.", "Northwind Traders", @"C:\Program Files\Northwind\Licensing\nwlic.exe", ServiceStartType.Manual, ServiceState.Stopped),
        Service("postgresql-x64-17", "PostgreSQL Server 17", "A database server.", "PostgreSQL Global Development Group", @"C:\Program Files\PostgreSQL\17\bin\pg_ctl.exe", ServiceStartType.Automatic, ServiceState.Running),
        Service("AdventureWorksAntiCheat", "Adventure Works Game Guard", "Protects online games from cheating.", "Adventure Works Cycles", @"C:\Program Files\Adventure Works\Guard\awguard.exe", ServiceStartType.Manual, ServiceState.Stopped),
        Service("Spooler", "Print Spooler", "Loads files to memory for later printing.", "Microsoft Corporation", @"C:\Windows\System32\spoolsv.exe", ServiceStartType.Automatic, ServiceState.Running, true),
        Service("WSearch", "Windows Search", "Indexes files, email and other content.", "Microsoft Corporation", @"C:\Windows\System32\SearchIndexer.exe", ServiceStartType.Automatic, ServiceState.Running, true),
        Service("BITS", "Background Intelligent Transfer Service", "Transfers files in the background using idle network bandwidth.", "Microsoft Corporation", @"C:\Windows\System32\svchost.exe", ServiceStartType.Manual, ServiceState.Running, true)
    ];
    #endregion

    #region Public Methods
    public IReadOnlyList<ServiceInfo> ReadAll()
    {
        lock (gate)
        {
            return services.ToList();
        }
    }

    public void SetStartType(string serviceName, ServiceStartType startType)
    {
        Change(serviceName, service => service with { StartType = startType });
    }

    public Task StartAsync(string serviceName, CancellationToken cancellationToken)
    {
        Change(serviceName, service => service with { State = ServiceState.Running });
        return Task.CompletedTask;
    }

    public Task StopAsync(string serviceName, CancellationToken cancellationToken)
    {
        Change(serviceName, service => service with { State = ServiceState.Stopped });
        return Task.CompletedTask;
    }
    #endregion

    #region Private Methods
    private void Change(string serviceName, Func<ServiceInfo, ServiceInfo> change)
    {
        lock (gate)
        {
            int index = services.FindIndex(service => string.Equals(service.Name, serviceName, StringComparison.OrdinalIgnoreCase));

            if (index >= 0)
                services[index] = change(services[index]);
        }
    }
    #endregion

    #region Static Methods
    private static ServiceInfo Service(string name, string displayName, string description, string publisher, string path, ServiceStartType startType, ServiceState state, bool isWindows = false)
    {
        return new ServiceInfo { Name = name, DisplayName = displayName, Description = description, Publisher = publisher, ExecutablePath = path, StartType = startType, State = state, IsWindowsService = isWindows };
    }
    #endregion
}
