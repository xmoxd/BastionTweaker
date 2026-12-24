using Bastion.Agent.Enums;
using Bastion.Agent.Hosting;
using Bastion.Core.Services;
using Bastion.Windows.Processes;
using Bastion.Windows.Unlock;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;

namespace Bastion.Agent;

internal static class Program
{
    #region Static Methods
    public static async Task<int> Main(string[] args)
    {
        // Helper modes started by the app. They need no services, so they start at once.
        if (args.Length > 0 && string.Equals(args[0], HolderLookup.Switch, StringComparison.Ordinal))
        {
            using Stream output = Console.OpenStandardOutput();
            return HolderLookup.Run(args[1..], output);
        }

        if (args.Length > 0 && string.Equals(args[0], RecycleBinMove.Switch, StringComparison.Ordinal))
            return RecycleBinMove.Run(args[1..]);

        using CancellationTokenSource cancellation = new CancellationTokenSource();
        Console.CancelKeyPress += (sender, eventArgs) =>
        {
            eventArgs.Cancel = true;
            cancellation.Cancel();
        };

        HostApplicationBuilder builder = AgentHostBuilder.Create(args);
        using IHost host = builder.Build();
        host.Services.GetRequiredService<HealthSnapshotScheduler>().Listen();

        AgentApplication application = host.Services.GetRequiredService<AgentApplication>();
        AgentExitCode exitCode = await application.RunAsync(args, cancellation.Token);
        return (int)exitCode;
    }
    #endregion
}
