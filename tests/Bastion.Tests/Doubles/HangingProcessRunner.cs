using Bastion.Core.Interfaces;
using Bastion.Core.Models;

namespace Bastion.Tests.Doubles;

/// <summary>
/// Behaves like a program that never finishes but is stopped when the caller cancels, as
/// the real runner stops a program. Counts the programs it was asked to start, and can
/// tell a test when one starts.
/// </summary>
public sealed class HangingProcessRunner : IProcessRunner
{
    #region Fields
    private int startCount;
    #endregion

    #region Events
    public event EventHandler? Started;
    #endregion

    #region Properties
    public int StartCount
    {
        get
        {
            return Volatile.Read(ref startCount);
        }
    }
    #endregion

    #region Public Methods
    public async Task<ProcessResult> RunAsync(string fileName, IReadOnlyList<string> arguments, IReadOnlyDictionary<string, string> environment, string? workingDirectory, TimeSpan timeout, CancellationToken cancellationToken)
    {
        Interlocked.Increment(ref startCount);
        Started?.Invoke(this, EventArgs.Empty);
        await Task.Delay(Timeout.Infinite, cancellationToken);
        return new ProcessResult();
    }

    public Task<ProcessResult> RunUtf8Async(string fileName, IReadOnlyList<string> arguments, IReadOnlyDictionary<string, string> environment, string? workingDirectory, TimeSpan timeout, CancellationToken cancellationToken)
    {
        return RunAsync(fileName, arguments, environment, workingDirectory, timeout, cancellationToken);
    }
    #endregion
}
