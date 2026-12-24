using System.Management;
using System.Runtime.InteropServices;
using Bastion.Core.Enums;
using Bastion.Core.Interfaces;

namespace Bastion.Windows.Services;

/// <summary>
/// Changes services through WMI's Win32_Service methods, the same calls the Services
/// console makes: ChangeStartMode, StartService and StopService. Starting and stopping
/// wait for the service to reach the new state, for up to a minute. Changing the start
/// type of a delayed-start service to Automatic keeps it delayed, since WMI leaves that
/// flag alone.
/// </summary>
public sealed class WindowsServiceController : IServiceController
{
    #region Constants
    private const string RunningState = "Running";
    private const string StoppedState = "Stopped";
    private const uint Success = 0;
    private const uint AlreadyRunning = 10;
    private const uint NotActive = 5;
    #endregion

    #region Static Fields
    private static readonly TimeSpan waitLimit = TimeSpan.FromMinutes(1);
    private static readonly TimeSpan pollInterval = TimeSpan.FromMilliseconds(250);
    #endregion

    #region Public Methods
    public void SetStartType(string serviceName, ServiceStartType startType)
    {
        string mode = startType switch
        {
            ServiceStartType.Automatic => "Automatic",
            ServiceStartType.Disabled => "Disabled",
            _ => "Manual"
        };

        uint code = Invoke(serviceName, "ChangeStartMode", mode);

        if (code != Success)
            throw new InvalidOperationException(Describe(code));
    }

    public async Task StartAsync(string serviceName, CancellationToken cancellationToken)
    {
        uint code = Invoke(serviceName, "StartService", null);

        if (code != Success && code != AlreadyRunning)
            throw new InvalidOperationException(Describe(code));

        await WaitForStateAsync(serviceName, RunningState, cancellationToken);
    }

    public async Task StopAsync(string serviceName, CancellationToken cancellationToken)
    {
        uint code = Invoke(serviceName, "StopService", null);

        if (code != Success && code != NotActive)
            throw new InvalidOperationException(Describe(code));

        await WaitForStateAsync(serviceName, StoppedState, cancellationToken);
    }
    #endregion

    #region Static Methods
    private static uint Invoke(string serviceName, string method, string? argument)
    {
        try
        {
            using ManagementObject service = Open(serviceName);
            object[]? arguments = argument == null ? null : [argument];
            object? result = service.InvokeMethod(method, arguments);
            return Convert.ToUInt32(result, System.Globalization.CultureInfo.InvariantCulture);
        }
        catch (Exception exception) when (exception is ManagementException || exception is COMException || exception is UnauthorizedAccessException)
        {
            throw new InvalidOperationException(exception.Message, exception);
        }
    }

    private static async Task WaitForStateAsync(string serviceName, string state, CancellationToken cancellationToken)
    {
        DateTime limit = DateTime.UtcNow + waitLimit;

        while (DateTime.UtcNow < limit)
        {
            using (ManagementObject service = Open(serviceName))
            {
                service.Get();

                if (string.Equals(service["State"] as string, state, StringComparison.OrdinalIgnoreCase))
                    return;
            }

            await Task.Delay(pollInterval, cancellationToken);
        }

        throw new InvalidOperationException($"The service did not reach the {state.ToLowerInvariant()} state within a minute.");
    }

    private static ManagementObject Open(string serviceName)
    {
        string escaped = serviceName.Replace("\\", "\\\\", StringComparison.Ordinal).Replace("'", "\\'", StringComparison.Ordinal);
        return new ManagementObject($"Win32_Service.Name='{escaped}'");
    }

    /// <summary>
    /// The meaning of a Win32_Service method's return code.
    /// </summary>
    private static string Describe(uint code)
    {
        return code switch
        {
            1 => "Windows does not support this for the service.",
            2 => "Access was denied. Bastion needs to run as administrator.",
            3 => "Other running services depend on it.",
            4 => "The service cannot take that control now.",
            6 => "The service did not respond in time.",
            7 => "The service did not respond to the request in time.",
            8 => "The service failed for an unknown reason.",
            9 => "Its program was not found.",
            12 => "A service it depends on is missing.",
            13 => "A service it depends on failed to start.",
            14 => "The service is turned off.",
            15 => "The service could not sign in.",
            16 => "The service is being removed.",
            _ => $"Windows returned code {code}."
        };
    }
    #endregion
}
