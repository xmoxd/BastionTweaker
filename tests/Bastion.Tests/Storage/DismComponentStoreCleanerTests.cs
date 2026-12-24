using Bastion.Core.Models;
using Bastion.Tests.Doubles;
using Bastion.Windows.Storage.Sources;

namespace Bastion.Tests.Storage;

/// <summary>
/// The component store's cleanup is DISM's standard StartComponentCleanup and never the
/// reset-base cleanup. A failure or missing administrator rights is reported, a restart
/// request is not a failure, and a cancelled clean never starts it.
/// </summary>
public sealed class DismComponentStoreCleanerTests
{
    #region Public Methods
    [Fact]
    public async Task DismRunsTheStandardCleanupAndNeverResetBaseAsync()
    {
        RecordingProcessRunner runner = new RecordingProcessRunner(new ProcessResult { ExitCode = 0 });

        await new DismComponentStoreCleaner(runner).CleanAsync(TestContext.Current.CancellationToken);

        ProcessCall call = Assert.Single(runner.Calls);
        Assert.Equal(Path.Join(Environment.SystemDirectory, "dism.exe"), call.FileName, ignoreCase: true);
        Assert.Equal(["/English", "/Online", "/Cleanup-Image", "/StartComponentCleanup"], call.Arguments);
        Assert.DoesNotContain(call.Arguments, argument => argument.Contains("ResetBase", StringComparison.OrdinalIgnoreCase));
    }

    [Theory]
    [InlineData(740, "administrator")]
    [InlineData(5, "exit code 5")]
    public async Task AFailedCleanupIsReportedAsync(int exitCode, string expectedText)
    {
        RecordingProcessRunner runner = new RecordingProcessRunner(new ProcessResult { ExitCode = exitCode });

        InvalidOperationException exception = await Assert.ThrowsAsync<InvalidOperationException>(() => new DismComponentStoreCleaner(runner).CleanAsync(TestContext.Current.CancellationToken));

        Assert.Contains(expectedText, exception.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task ARestartRequestIsNotAFailureAsync()
    {
        RecordingProcessRunner runner = new RecordingProcessRunner(new ProcessResult { ExitCode = 3010 });

        await new DismComponentStoreCleaner(runner).CleanAsync(TestContext.Current.CancellationToken);

        Assert.Single(runner.Calls);
    }

    [Fact]
    public async Task ACancelledCleanNeverStartsTheCleanupAsync()
    {
        RecordingProcessRunner runner = new RecordingProcessRunner(new ProcessResult { ExitCode = 0 });
        using CancellationTokenSource cancelled = new CancellationTokenSource();
        await cancelled.CancelAsync();

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => new DismComponentStoreCleaner(runner).CleanAsync(cancelled.Token));

        Assert.Empty(runner.Calls);
    }
    #endregion
}
