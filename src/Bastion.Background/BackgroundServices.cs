using Bastion.Core.Interfaces;
using Bastion.Windows.Hosting;
using Bastion.Windows.Security;
using Microsoft.Extensions.DependencyInjection;

namespace Bastion.Background;

/// <summary>
/// The services Bastion.Background needs: the scan and cleaning services the app and the
/// agent share, and the automatic scan runner.
/// </summary>
public static class BackgroundServices
{
    #region Static Methods
    public static IServiceCollection Create()
    {
        ServiceCollection services = new ServiceCollection();
        services.AddSingleton<IElevationService, ElevationService>();
        services.AddBastionStorageScan();
        services.AddBastionCleaning(AppContext.BaseDirectory);
        services.AddBastionServices();
        services.AddBastionTweaks();
        services.AddBastionUnlock();
        services.AddBastionAutoScan();
        services.AddBastionPersonal();
        services.AddBastionGaming();
        services.AddSingleton<GameWatchCommand>();
        services.AddSingleton<BackgroundApplication>();
        return services;
    }
    #endregion
}
