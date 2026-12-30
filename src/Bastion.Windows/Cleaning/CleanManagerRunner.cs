using System.Globalization;
using Bastion.Core.Enums;
using Bastion.Core.Interfaces;
using Bastion.Core.Models;
using Bastion.Core.Services;

namespace Bastion.Windows.Cleaning;

/// <summary>
/// Runs one of Windows' Disk Cleanup handlers the way a saved Disk Cleanup setting does:
/// it ticks only that handler under its own setting number (StateFlags6517 under
/// HKLM\...\Explorer\VolumeCaches), runs "cleanmgr /sagerun:6517" and clears the tick again,
/// whatever happens. Only the Update Cleanup and Delivery Optimization Files handlers are
/// ever ticked, and before a run both are cleared, so a run interrupted earlier can never
/// widen this one. Ticking needs administrator rights, so nothing runs unelevated.
/// </summary>
public sealed class CleanManagerRunner : IWindowsCleanupRunner
{
    #region Constants
    private const string VolumeCachesKey = @"SOFTWARE\Microsoft\Windows\CurrentVersion\Explorer\VolumeCaches";
    private const string CleanManagerFileName = "cleanmgr.exe";
    private const int SettingNumber = 6517;
    private const string TickedValue = "2";
    #endregion

    #region Static Fields
    private static readonly string[] handlers = [CleanRules.UpdateCleanupHandler, CleanRules.DeliveryOptimizationHandler];
    private static readonly string stateFlagsName = "StateFlags" + SettingNumber.ToString(CultureInfo.InvariantCulture);
    private static readonly TimeSpan timeout = TimeSpan.FromHours(2);
    #endregion

    #region Fields
    private readonly IRegistryAccess registry;
    private readonly IProcessRunner processRunner;
    private readonly IElevationService elevationService;
    #endregion

    public CleanManagerRunner(IRegistryAccess registry, IProcessRunner processRunner, IElevationService elevationService)
    {
        this.registry = registry;
        this.processRunner = processRunner;
        this.elevationService = elevationService;
    }

    #region Public Methods
    public async Task RunAsync(string handlerName, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();

        if (!handlers.Contains(handlerName, StringComparer.Ordinal))
            throw new InvalidOperationException($"'{handlerName}' is not a cleanup Bastion runs.");

        if (!elevationService.IsProcessElevated())
            throw new InvalidOperationException("Windows' own cleanup needs administrator rights.");

        string handlerKey = Path.Join(VolumeCachesKey, handlerName);

        if (registry.ReadStrings(RegistryRoot.LocalMachine, handlerKey).Count == 0)
            throw new InvalidOperationException($"This version of Windows has no '{handlerName}' cleanup.");

        ClearTicks();

        try
        {
            registry.WriteValue(RegistryRoot.LocalMachine, handlerKey, stateFlagsName, new RegistryValueData(RegistryValueType.Dword, TickedValue));
            string cleanManager = Path.Join(Environment.SystemDirectory, CleanManagerFileName);
            ProcessResult result = await processRunner.RunAsync(cleanManager, ["/sagerun:" + SettingNumber.ToString(CultureInfo.InvariantCulture)], new Dictionary<string, string>(StringComparer.Ordinal), null, timeout, CancellationToken.None);

            if (result.ExitCode != 0)
                throw new InvalidOperationException($"Windows' cleanup '{handlerName}' did not finish (exit code {result.ExitCode}).");
        }
        finally
        {
            ClearTicks();
        }
    }
    #endregion

    #region Private Methods
    private void ClearTicks()
    {
        foreach (string handler in handlers)
        {
            string key = Path.Join(VolumeCachesKey, handler);

            if (registry.ReadValue(RegistryRoot.LocalMachine, key, stateFlagsName) != null)
                registry.DeleteValue(RegistryRoot.LocalMachine, key, stateFlagsName);
        }
    }
    #endregion
}
