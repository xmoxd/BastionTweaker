using Bastion.Core.Interfaces;
using Bastion.Core.Models;

namespace Bastion.Tests.Doubles;

/// <summary>
/// Records every process start: program, arguments, environment and working folder.
/// It either passes the call on to another runner or answers with a fixed result.
/// </summary>
public sealed class RecordingProcessRunner : IProcessRunner
{
    #region Fields
    private readonly IProcessRunner? inner;
    private readonly ProcessResult? fixedResult;
    private readonly List<ProcessCall> calls = [];
    #endregion

    #region Properties
    public IReadOnlyList<ProcessCall> Calls
    {
        get
        {
            lock (calls)
            {
                return calls.ToList();
            }
        }
    }
    #endregion

    public RecordingProcessRunner(IProcessRunner inner)
    {
        this.inner = inner;
    }

    public RecordingProcessRunner(ProcessResult fixedResult)
    {
        this.fixedResult = fixedResult;
    }

    #region Public Methods
    public Task<ProcessResult> RunAsync(string fileName, IReadOnlyList<string> arguments, IReadOnlyDictionary<string, string> environment, string? workingDirectory, TimeSpan timeout, CancellationToken cancellationToken)
    {
        Record(fileName, arguments, environment, workingDirectory);
        return inner != null ? inner.RunAsync(fileName, arguments, environment, workingDirectory, timeout, cancellationToken) : Task.FromResult(fixedResult!);
    }

    public Task<ProcessResult> RunUtf8Async(string fileName, IReadOnlyList<string> arguments, IReadOnlyDictionary<string, string> environment, string? workingDirectory, TimeSpan timeout, CancellationToken cancellationToken)
    {
        Record(fileName, arguments, environment, workingDirectory);
        return inner != null ? inner.RunUtf8Async(fileName, arguments, environment, workingDirectory, timeout, cancellationToken) : Task.FromResult(fixedResult!);
    }
    #endregion

    #region Private Methods
    private void Record(string fileName, IReadOnlyList<string> arguments, IReadOnlyDictionary<string, string> environment, string? workingDirectory)
    {
        lock (calls)
        {
            calls.Add(new ProcessCall(fileName, arguments.ToList(), new Dictionary<string, string>(environment, StringComparer.OrdinalIgnoreCase), workingDirectory));
        }
    }
    #endregion
}

/// <summary>
/// One process start seen by <see cref="RecordingProcessRunner"/>.
/// </summary>
public sealed record ProcessCall(string FileName, IReadOnlyList<string> Arguments, IReadOnlyDictionary<string, string> Environment, string? WorkingDirectory);
