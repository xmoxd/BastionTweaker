using System.Diagnostics;
using System.Text;
using Bastion.Core.Interfaces;
using Bastion.Core.Models;

namespace Bastion.Windows.Processes;

/// <summary>
/// Runs a command-line tool without a window and captures both output streams. The
/// process is killed, with its children, when the timeout passes or the caller cancels.
/// By default the tool runs with this process's rights; <see cref="WithUserToken"/> runs
/// it with the signed-in user's non-elevated token instead.
/// </summary>
public sealed class ProcessRunner : IProcessRunner
{
    #region Constants
    private const int ReadBufferSize = 4096;
    #endregion

    #region Fields
    private readonly IProcessStarter starter;
    #endregion

    public ProcessRunner()
    {
        starter = new DirectProcessStarter();
    }

    internal ProcessRunner(IProcessStarter starter)
    {
        this.starter = starter;
    }

    #region Public Methods
    public Task<ProcessResult> RunAsync(string fileName, IReadOnlyList<string> arguments, IReadOnlyDictionary<string, string> environment, string? workingDirectory, TimeSpan timeout, CancellationToken cancellationToken)
    {
        return RunCoreAsync(fileName, arguments, environment, workingDirectory, null, timeout, cancellationToken);
    }

    public Task<ProcessResult> RunUtf8Async(string fileName, IReadOnlyList<string> arguments, IReadOnlyDictionary<string, string> environment, string? workingDirectory, TimeSpan timeout, CancellationToken cancellationToken)
    {
        return RunCoreAsync(fileName, arguments, environment, workingDirectory, Encoding.UTF8, timeout, cancellationToken);
    }
    #endregion

    #region Private Methods
    private async Task<ProcessResult> RunCoreAsync(string fileName, IReadOnlyList<string> arguments, IReadOnlyDictionary<string, string> environment, string? workingDirectory, Encoding? outputEncoding, TimeSpan timeout, CancellationToken cancellationToken)
    {
        using StartedProcess started = starter.Start(fileName, arguments, environment, workingDirectory, outputEncoding);
        Process process = started.Process;
        using CancellationTokenSource timeoutSource = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        timeoutSource.CancelAfter(timeout);

        Task<string> outputTask = started.Output.ReadToEndAsync(timeoutSource.Token);
        Task<string> errorTask = started.Error.ReadToEndAsync(timeoutSource.Token);

        try
        {
            await process.WaitForExitAsync(timeoutSource.Token);
        }
        catch (OperationCanceledException)
        {
            await StopAsync(process, outputTask, errorTask);

            if (cancellationToken.IsCancellationRequested)
                throw;

            throw new TimeoutException(DescribeTimeout(fileName, timeout));
        }

        return new ProcessResult
        {
            ExitCode = process.ExitCode,
            Output = await outputTask,
            ErrorOutput = await errorTask
        };
    }
    #endregion

    #region Static Methods
    /// <summary>
    /// A runner that starts programs with the signed-in user's non-elevated token, taken
    /// from the Windows shell. Starting fails with <see cref="UserRightsUnavailableException"/>
    /// when no such token is available.
    /// </summary>
    public static ProcessRunner WithUserToken()
    {
        return new ProcessRunner(new ShellTokenProcessStarter());
    }

    /// <summary>
    /// Says how long the program was given, in seconds below a minute and in minutes above.
    /// </summary>
    private static string DescribeTimeout(string fileName, TimeSpan timeout)
    {
        string limit = timeout < TimeSpan.FromMinutes(1) ? $"{timeout.TotalSeconds:0} seconds" : $"{timeout.TotalMinutes:0} minutes";
        return $"'{Path.GetFileName(fileName)}' did not finish within {limit}.";
    }

    /// <summary>
    /// Kills the program and its children if it is still running, then lets the stream
    /// readers finish so no read outlives the process object.
    /// </summary>
    private static async Task StopAsync(Process process, Task<string> outputTask, Task<string> errorTask)
    {
        try
        {
            if (!process.HasExited)
                process.Kill(true);
        }
        catch (InvalidOperationException)
        {
            // It exited between the check and the kill.
        }

        Task<string>[] readers = [outputTask, errorTask];

        foreach (Task<string> reader in readers)
        {
            try
            {
                await reader;
            }
            catch (OperationCanceledException)
            {
                // The timeout or the caller also cancelled the reader.
            }
            catch (IOException)
            {
                // The stream closed with the process.
            }
        }
    }
    #endregion
}
