using Bastion.Core.Interfaces;
using Bastion.Core.Models;

namespace Bastion.Windows.Processes;

/// <summary>
/// Runs programs with the signed-in user's own rights, whether or not Bastion is
/// elevated. Without elevation that is simply this process's rights; when elevated, the
/// program is started with the user's non-elevated token instead, and when that is not
/// possible the run fails with <see cref="UserRightsUnavailableException"/> rather than
/// running the program elevated.
/// </summary>
public sealed class UserRightsProcessRunner : IProcessRunner
{
    #region Fields
    private readonly IElevationService elevationService;
    private readonly IProcessRunner ownRightsRunner;
    private readonly IProcessRunner unelevatedRunner;
    #endregion

    public UserRightsProcessRunner(IElevationService elevationService, IProcessRunner ownRightsRunner, IProcessRunner unelevatedRunner)
    {
        this.elevationService = elevationService;
        this.ownRightsRunner = ownRightsRunner;
        this.unelevatedRunner = unelevatedRunner;
    }

    #region Public Methods
    public Task<ProcessResult> RunAsync(string fileName, IReadOnlyList<string> arguments, IReadOnlyDictionary<string, string> environment, string? workingDirectory, TimeSpan timeout, CancellationToken cancellationToken)
    {
        return Choose().RunAsync(fileName, arguments, environment, workingDirectory, timeout, cancellationToken);
    }

    public Task<ProcessResult> RunUtf8Async(string fileName, IReadOnlyList<string> arguments, IReadOnlyDictionary<string, string> environment, string? workingDirectory, TimeSpan timeout, CancellationToken cancellationToken)
    {
        return Choose().RunUtf8Async(fileName, arguments, environment, workingDirectory, timeout, cancellationToken);
    }
    #endregion

    #region Private Methods
    private IProcessRunner Choose()
    {
        return elevationService.IsProcessElevated() ? unelevatedRunner : ownRightsRunner;
    }
    #endregion

    #region Static Methods
    /// <summary>
    /// The runner Bastion uses for git: this process's rights when not elevated, the
    /// signed-in user's shell token when elevated.
    /// </summary>
    public static UserRightsProcessRunner Create(IElevationService elevationService)
    {
        return new UserRightsProcessRunner(elevationService, new ProcessRunner(), ProcessRunner.WithUserToken());
    }
    #endregion
}
