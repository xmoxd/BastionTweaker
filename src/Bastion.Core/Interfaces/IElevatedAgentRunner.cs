using Bastion.Core.Enums;

namespace Bastion.Core.Interfaces;

/// <summary>
/// Runs one agent command with administrator rights, after the Windows prompt.
/// </summary>
public interface IElevatedAgentRunner
{
    public Task<ElevatedRunResult> RunAsync(IReadOnlyList<string> arguments, CancellationToken cancellationToken);
}
