using Bastion.Core.Enums;
using Bastion.Core.Interfaces;

namespace Bastion.Agent.Hosting;

/// <summary>
/// The agent never starts another agent for a startup change: an entry that needs
/// administrator rights fails here unless the agent itself runs as administrator, which
/// is how the app starts it.
/// </summary>
public sealed class AgentElevationRunner : IElevatedAgentRunner
{
    #region Public Methods
    public Task<ElevatedRunResult> RunAsync(IReadOnlyList<string> arguments, CancellationToken cancellationToken)
    {
        return Task.FromResult(ElevatedRunResult.Failed);
    }
    #endregion
}
