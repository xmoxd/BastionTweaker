using Bastion.Core.Interfaces;
using Bastion.Core.Models;

namespace Bastion.Tests.Doubles;

/// <summary>
/// Behaves like a program that never finishes: every run ends with the timeout the real
/// runner reports.
/// </summary>
public sealed class TimingOutProcessRunner : IProcessRunner
{
    #region Public Methods
    public Task<ProcessResult> RunAsync(string fileName, IReadOnlyList<string> arguments, IReadOnlyDictionary<string, string> environment, string? workingDirectory, TimeSpan timeout, CancellationToken cancellationToken)
    {
        throw new TimeoutException($"'{Path.GetFileName(fileName)}' did not finish within {timeout.TotalSeconds:0} seconds.");
    }

    public Task<ProcessResult> RunUtf8Async(string fileName, IReadOnlyList<string> arguments, IReadOnlyDictionary<string, string> environment, string? workingDirectory, TimeSpan timeout, CancellationToken cancellationToken)
    {
        return RunAsync(fileName, arguments, environment, workingDirectory, timeout, cancellationToken);
    }
    #endregion
}
