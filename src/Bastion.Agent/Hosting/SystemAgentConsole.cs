using Bastion.Agent.Interfaces;

namespace Bastion.Agent.Hosting;

/// <summary>
/// Writes to the standard output and standard error of the agent process.
/// </summary>
public sealed class SystemAgentConsole : IAgentConsole
{
    #region Properties
    public TextWriter Output
    {
        get
        {
            return Console.Out;
        }
    }

    public TextWriter ErrorOutput
    {
        get
        {
            return Console.Error;
        }
    }
    #endregion
}
