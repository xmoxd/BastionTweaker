using Bastion.Background.Enums;
using Bastion.Core.Enums;
using Bastion.Core.Services;
using Bastion.Windows.Install;
using Microsoft.Extensions.DependencyInjection;

namespace Bastion.Background;

internal static class Program
{
    #region Static Methods
    public static async Task<int> Main(string[] args)
    {
        BackgroundCommand? command = BackgroundCommandLine.Parse(args);

        if (command == null)
            return (int)BackgroundExitCode.UsageError;

        // The setup program and the uninstaller ask Bastion to close before they change its
        // files. A scan then stops, and a game session puts every program back first.
        using CancellationTokenSource stop = new CancellationTokenSource();
        using CloseSignal? closeSignal = CloseSignal.Listen(stop.Cancel);

        try
        {
            using ServiceProvider services = BackgroundServices.Create().BuildServiceProvider();
            BackgroundApplication application = services.GetRequiredService<BackgroundApplication>();
            return (int)await application.RunAsync(command.Value, stop.Token);
        }
        catch (OperationCanceledException) when (stop.IsCancellationRequested)
        {
            return (int)BackgroundExitCode.Success;
        }
        // InvalidDataException: a data file could not be read. The background program never
        // sets one aside; the app does that when it next starts.
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or InvalidOperationException or InvalidDataException)
        {
            return (int)BackgroundExitCode.Failed;
        }
    }
    #endregion
}
