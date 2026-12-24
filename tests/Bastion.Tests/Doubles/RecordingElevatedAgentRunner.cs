using Bastion.Core.Enums;
using Bastion.Core.Interfaces;

namespace Bastion.Tests.Doubles;

/// <summary>
/// Records the agent commands that would run elevated and answers as a test says.
/// </summary>
public sealed class RecordingElevatedAgentRunner : IElevatedAgentRunner
{
    #region Properties
    public ElevatedRunResult Result { get; set; } = ElevatedRunResult.Succeeded;

    public List<IReadOnlyList<string>> Runs { get; } = [];
    #endregion

    #region Public Methods
    public Task<ElevatedRunResult> RunAsync(IReadOnlyList<string> arguments, CancellationToken cancellationToken)
    {
        Runs.Add(arguments.ToList());
        return Task.FromResult(Result);
    }
    #endregion
}
