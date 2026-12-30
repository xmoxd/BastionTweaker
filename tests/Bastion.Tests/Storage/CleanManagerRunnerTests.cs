using Bastion.Core.Enums;
using Bastion.Core.Models;
using Bastion.Core.Services;
using Bastion.Tests.Doubles;
using Bastion.Windows.Cleaning;

namespace Bastion.Tests.Storage;

/// <summary>
/// Windows' own cleanup runs as a saved Disk Cleanup setting: only the one handler is
/// ticked, cleanmgr runs that setting, and the tick is cleared again whatever happens. A
/// stale tick from an earlier run is cleared first, nothing runs unelevated, and only the
/// two handlers Bastion uses are ever run. No test starts the real cleanmgr.
/// </summary>
public sealed class CleanManagerRunnerTests
{
    #region Constants
    private const string VolumeCaches = @"SOFTWARE\Microsoft\Windows\CurrentVersion\Explorer\VolumeCaches";
    private const string StateFlags = "StateFlags6517";
    #endregion

    #region Public Methods
    [Fact]
    public async Task OnlyTheOneHandlerIsTickedForTheRunAndClearedAfterwardsAsync()
    {
        FakeRegistry registry = CreateRegistry();
        registry.SetValue(RegistryRoot.LocalMachine, Path.Join(VolumeCaches, CleanRules.DeliveryOptimizationHandler), StateFlags, new RegistryValueData(RegistryValueType.Dword, "2"));
        RecordingProcessRunner runner = new RecordingProcessRunner(new ProcessResult { ExitCode = 0 });

        await new CleanManagerRunner(registry, runner, new FixedElevationService(true)).RunAsync(CleanRules.UpdateCleanupHandler, TestContext.Current.CancellationToken);

        ProcessCall call = Assert.Single(runner.Calls);
        Assert.Equal(Path.Join(Environment.SystemDirectory, "cleanmgr.exe"), call.FileName, ignoreCase: true);
        Assert.Equal(["/sagerun:6517"], call.Arguments);
        Assert.True(registry.WriteCount > 0);
        Assert.Null(registry.ReadValue(RegistryRoot.LocalMachine, Path.Join(VolumeCaches, CleanRules.UpdateCleanupHandler), StateFlags));
        Assert.Null(registry.ReadValue(RegistryRoot.LocalMachine, Path.Join(VolumeCaches, CleanRules.DeliveryOptimizationHandler), StateFlags));
    }

    [Fact]
    public async Task NothingRunsUnelevatedOrForAnotherHandlerAsync()
    {
        FakeRegistry registry = CreateRegistry();
        RecordingProcessRunner runner = new RecordingProcessRunner(new ProcessResult { ExitCode = 0 });

        await Assert.ThrowsAsync<InvalidOperationException>(() => new CleanManagerRunner(registry, runner, new FixedElevationService(false)).RunAsync(CleanRules.UpdateCleanupHandler, TestContext.Current.CancellationToken));
        await Assert.ThrowsAsync<InvalidOperationException>(() => new CleanManagerRunner(registry, runner, new FixedElevationService(true)).RunAsync("Downloaded Program Files", TestContext.Current.CancellationToken));

        Assert.Empty(runner.Calls);
        Assert.Equal(0, registry.WriteCount);
    }

    [Fact]
    public async Task AFailedRunIsReportedAndStillClearsTheTickAsync()
    {
        FakeRegistry registry = CreateRegistry();
        RecordingProcessRunner runner = new RecordingProcessRunner(new ProcessResult { ExitCode = 3 });

        await Assert.ThrowsAsync<InvalidOperationException>(() => new CleanManagerRunner(registry, runner, new FixedElevationService(true)).RunAsync(CleanRules.DeliveryOptimizationHandler, TestContext.Current.CancellationToken));

        Assert.Null(registry.ReadValue(RegistryRoot.LocalMachine, Path.Join(VolumeCaches, CleanRules.DeliveryOptimizationHandler), StateFlags));
    }
    #endregion

    #region Static Methods
    private static FakeRegistry CreateRegistry()
    {
        FakeRegistry registry = new FakeRegistry();
        registry.SetString(RegistryRoot.LocalMachine, Path.Join(VolumeCaches, CleanRules.UpdateCleanupHandler), string.Empty, "{D6DA5B4A-0000-0000-0000-000000000000}");
        registry.SetString(RegistryRoot.LocalMachine, Path.Join(VolumeCaches, CleanRules.DeliveryOptimizationHandler), string.Empty, "{D6DA5B4A-0000-0000-0000-000000000001}");
        registry.ResetWriteCount();
        return registry;
    }
    #endregion
}
