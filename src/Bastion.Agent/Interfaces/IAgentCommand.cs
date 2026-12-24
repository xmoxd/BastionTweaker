using Bastion.Agent.Enums;

namespace Bastion.Agent.Interfaces;

/// <summary>
/// One unit of work the agent can perform, selected by name from the
/// first command-line argument.
/// </summary>
public interface IAgentCommand
{
    /// <summary>
    /// Name typed on the command line, matched without regard to case.
    /// </summary>
    public string Name { get; }

    /// <summary>
    /// One English line shown in the usage text.
    /// </summary>
    public string Description { get; }

    /// <summary>
    /// True when the command must run elevated. The agent refuses such a command when it
    /// was started without administrator rights. Read-only commands that degrade
    /// gracefully without elevation return false.
    /// </summary>
    public bool RequiresElevation { get; }

    /// <summary>
    /// Runs the command with the arguments that follow its name.
    /// </summary>
    public Task<AgentExitCode> ExecuteAsync(IReadOnlyList<string> arguments, CancellationToken cancellationToken);
}
