using Bastion.Agent.Enums;
using Bastion.Agent.Interfaces;

namespace Bastion.Tests.Doubles;

/// <summary>
/// An agent command that records how it was called and returns a chosen exit code,
/// or throws when asked to.
/// </summary>
public sealed class RecordingAgentCommand : IAgentCommand
{
    #region Fields
    private readonly AgentExitCode exitCode;
    private readonly Exception? failure;
    #endregion

    #region Properties
    public string Name { get; }

    public string Description { get; } = "Test command.";

    public bool RequiresElevation { get; }

    public int ExecutionCount { get; private set; }

    public IReadOnlyList<string> ReceivedArguments { get; private set; } = [];
    #endregion

    public RecordingAgentCommand(string name, AgentExitCode exitCode, Exception? failure) : this(name, exitCode, failure, true)
    {
    }

    public RecordingAgentCommand(string name, AgentExitCode exitCode, Exception? failure, bool requiresElevation)
    {
        Name = name;
        this.exitCode = exitCode;
        this.failure = failure;
        RequiresElevation = requiresElevation;
    }

    #region Public Methods
    public Task<AgentExitCode> ExecuteAsync(IReadOnlyList<string> arguments, CancellationToken cancellationToken)
    {
        ExecutionCount++;
        ReceivedArguments = arguments;

        if (failure != null)
            throw failure;

        return Task.FromResult(exitCode);
    }
    #endregion
}
