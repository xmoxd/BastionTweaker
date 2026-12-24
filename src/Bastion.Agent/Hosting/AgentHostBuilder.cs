using Bastion.Agent.Commands;
using Bastion.Agent.Interfaces;
using Bastion.Core.Interfaces;
using Bastion.Windows.Hosting;
using Bastion.Windows.Security;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;

namespace Bastion.Agent.Hosting;

/// <summary>
/// Composes the agent's services. Commands are registered here as
/// <see cref="IAgentCommand"/> singletons; the scan and cleaning services come from
/// <see cref="BastionServices"/>, shared with the app.
/// Tests call <see cref="Create"/> and replace services before building.
/// </summary>
public static class AgentHostBuilder
{
    #region Static Methods
    public static HostApplicationBuilder Create(string[] arguments)
    {
        HostApplicationBuilderSettings settings = new HostApplicationBuilderSettings
        {
            Args = arguments,
            ContentRootPath = AppContext.BaseDirectory
        };

        HostApplicationBuilder builder = Host.CreateApplicationBuilder(settings);
        builder.Services.AddSingleton<IElevationService, ElevationService>();
        builder.Services.AddSingleton<IAgentConsole, SystemAgentConsole>();
        builder.Services.AddSingleton<IElevatedRelauncher, ProcessElevatedRelauncher>();
        builder.Services.AddSingleton<AgentApplication>();
        builder.Services.AddBastionStorageScan();
        builder.Services.AddSingleton<IAgentCommand, ScanCommand>();
        builder.Services.AddBastionCleaning(AppContext.BaseDirectory);
        builder.Services.AddSingleton<IAgentCommand, CleanCommand>();
        builder.Services.AddSingleton<IAgentCommand, JournalCommand>();
        builder.Services.AddSingleton<IAgentCommand, ExcludeCommand>();
        builder.Services.AddBastionStartup();
        builder.Services.AddSingleton<IElevatedAgentRunner, AgentElevationRunner>();
        builder.Services.AddSingleton<IAgentCommand, StartupCommand>();
        builder.Services.AddBastionServices();
        builder.Services.AddBastionTweaks();
        builder.Services.AddSingleton<IAgentCommand, TweaksCommand>();
        builder.Services.AddBastionUnlock();
        builder.Services.AddBastionAutoScan();
        builder.Services.AddSingleton<IAgentCommand, CheckInstallCommand>();
        builder.Services.AddSingleton<IAgentCommand, RefreshTasksCommand>();
        builder.Services.AddSingleton<IAgentCommand, PrepareUninstallCommand>();
        // After the journals: a change made from the command line takes its snapshot at once.
        builder.Services.AddBastionHealthSnapshots(TimeSpan.Zero);
        return builder;
    }
    #endregion
}
