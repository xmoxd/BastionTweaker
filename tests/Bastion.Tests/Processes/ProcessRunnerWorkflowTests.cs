using System.Diagnostics;
using System.Text;
using Bastion.Core.Models;
using Bastion.Tests.Fixtures;
using Bastion.Windows.Processes;

namespace Bastion.Tests.Processes;

/// <summary>
/// Running a command-line tool: output written as UTF-8 is read as UTF-8 when asked, and a
/// tool that runs too long is stopped at its timeout, or as soon as the caller cancels,
/// with a message that names the time it was given.
/// </summary>
[Collection(TimingGroup.Name)]
public sealed class ProcessRunnerWorkflowTests : IDisposable
{
    #region Fields
    private readonly TemporaryFolder folder = new TemporaryFolder();
    #endregion

    #region Public Methods
    [Fact]
    public async Task Utf8OutputIsReadAsUtf8Async()
    {
        const string text = "Café – bin ☕";
        string file = Path.Join(folder.Root, "utf8.txt");
        await File.WriteAllTextAsync(file, text, new UTF8Encoding(false), TestContext.Current.CancellationToken);
        ProcessRunner runner = new ProcessRunner();

        ProcessResult result = await runner.RunUtf8Async(CommandShell(), ["/c", "type", file], new Dictionary<string, string>(), Environment.SystemDirectory, TimeSpan.FromMinutes(1), TestContext.Current.CancellationToken);

        Assert.Equal(0, result.ExitCode);
        Assert.Equal(text, result.Output);
    }

    [Fact]
    public async Task AToolThatRunsTooLongIsStoppedAtItsTimeoutAsync()
    {
        ProcessRunner runner = new ProcessRunner();
        Stopwatch stopwatch = Stopwatch.StartNew();

        // Would keep running for about half a minute.
        TimeoutException exception = await Assert.ThrowsAsync<TimeoutException>(() => runner.RunUtf8Async(CommandShell(), ["/c", "ping -n 30 127.0.0.1 >nul"], new Dictionary<string, string>(), Environment.SystemDirectory, TimeSpan.FromSeconds(1), TestContext.Current.CancellationToken));

        Assert.True(stopwatch.Elapsed < TimeSpan.FromSeconds(10), $"Took {stopwatch.Elapsed}.");
        Assert.Equal("'cmd.exe' did not finish within 1 seconds.", exception.Message);
    }

    [Fact]
    public async Task CancellingStopsTheToolPromptlyAsync()
    {
        ProcessRunner runner = new ProcessRunner();
        using CancellationTokenSource cancellation = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);
        cancellation.CancelAfter(TimeSpan.FromMilliseconds(500));
        Stopwatch stopwatch = Stopwatch.StartNew();

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => runner.RunAsync(CommandShell(), ["/c", "ping -n 30 127.0.0.1 >nul"], new Dictionary<string, string>(), Environment.SystemDirectory, TimeSpan.FromMinutes(1), cancellation.Token));

        Assert.True(stopwatch.Elapsed < TimeSpan.FromSeconds(5), $"Took {stopwatch.Elapsed}.");
    }
    #endregion

    #region Interface Implementations
    void IDisposable.Dispose()
    {
        ((IDisposable)folder).Dispose();
    }
    #endregion

    #region Static Methods
    private static string CommandShell()
    {
        return Path.Join(Environment.SystemDirectory, "cmd.exe");
    }
    #endregion
}
