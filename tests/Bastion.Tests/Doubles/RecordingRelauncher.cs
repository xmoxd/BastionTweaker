using Bastion.Agent.Interfaces;

namespace Bastion.Tests.Doubles;

/// <summary>
/// Stands in for the elevated relaunch: records the arguments and answers with a chosen
/// exit code, or null to act as if the user declined the consent prompt.
/// </summary>
public sealed class RecordingRelauncher : IElevatedRelauncher
{
    #region Fields
    private readonly int? exitCode;
    #endregion

    #region Properties
    public int RelaunchCount { get; private set; }

    public IReadOnlyList<string> ReceivedArguments { get; private set; } = [];
    #endregion

    public RecordingRelauncher(int? exitCode)
    {
        this.exitCode = exitCode;
    }

    #region Public Methods
    public Task<int?> RelaunchElevatedAsync(IReadOnlyList<string> arguments, CancellationToken cancellationToken)
    {
        RelaunchCount++;
        ReceivedArguments = arguments;
        return Task.FromResult(exitCode);
    }
    #endregion
}
