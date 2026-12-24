namespace Bastion.Agent.Interfaces;

/// <summary>
/// The text streams the agent writes to. The real agent uses the process console;
/// tests substitute in-memory writers.
/// </summary>
public interface IAgentConsole
{
    /// <summary>
    /// Stream for normal output.
    /// </summary>
    public TextWriter Output { get; }

    /// <summary>
    /// Stream for errors and diagnostics.
    /// </summary>
    public TextWriter ErrorOutput { get; }
}
