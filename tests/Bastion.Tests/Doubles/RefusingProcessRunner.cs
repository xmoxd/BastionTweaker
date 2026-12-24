using Bastion.Core.Interfaces;
using Bastion.Core.Models;
using Bastion.Windows.Processes;

namespace Bastion.Tests.Doubles;

/// <summary>
/// Stands in for an elevated Bastion that cannot get the signed-in user's own rights:
/// every run fails the way the user-token starter does.
/// </summary>
public sealed class RefusingProcessRunner : IProcessRunner
{
    #region Public Methods
    public Task<ProcessResult> RunAsync(string fileName, IReadOnlyList<string> arguments, IReadOnlyDictionary<string, string> environment, string? workingDirectory, TimeSpan timeout, CancellationToken cancellationToken)
    {
        throw new UserRightsUnavailableException($"'{Path.GetFileName(fileName)}' could not be started with your own rights.");
    }

    public Task<ProcessResult> RunUtf8Async(string fileName, IReadOnlyList<string> arguments, IReadOnlyDictionary<string, string> environment, string? workingDirectory, TimeSpan timeout, CancellationToken cancellationToken)
    {
        throw new UserRightsUnavailableException($"'{Path.GetFileName(fileName)}' could not be started with your own rights.");
    }
    #endregion
}
