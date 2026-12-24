using Bastion.Core.Interfaces;
using Bastion.Core.Models;

namespace Bastion.Tests.Doubles;

/// <summary>
/// Answers every process run with recorded output and remembers the programs asked for.
/// </summary>
public sealed class RecordedProcessRunner : IProcessRunner
{
    #region Fields
    private readonly ProcessResult result;
    private readonly List<string> startedPrograms = [];
    #endregion

    #region Properties
    public IReadOnlyList<string> StartedPrograms
    {
        get
        {
            return startedPrograms;
        }
    }
    #endregion

    public RecordedProcessRunner(int exitCode, string output)
    {
        result = new ProcessResult { ExitCode = exitCode, Output = output };
    }

    #region Public Methods
    public Task<ProcessResult> RunAsync(string fileName, IReadOnlyList<string> arguments, IReadOnlyDictionary<string, string> environment, string? workingDirectory, TimeSpan timeout, CancellationToken cancellationToken)
    {
        lock (startedPrograms)
        {
            startedPrograms.Add(Path.GetFileName(fileName));
        }

        return Task.FromResult(result);
    }

    public Task<ProcessResult> RunUtf8Async(string fileName, IReadOnlyList<string> arguments, IReadOnlyDictionary<string, string> environment, string? workingDirectory, TimeSpan timeout, CancellationToken cancellationToken)
    {
        return RunAsync(fileName, arguments, environment, workingDirectory, timeout, cancellationToken);
    }
    #endregion
}
