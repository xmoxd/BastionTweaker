using Bastion.Agent.Interfaces;

namespace Bastion.Tests.Doubles;

/// <summary>
/// Captures what the agent writes so tests can inspect it.
/// </summary>
public sealed class StringAgentConsole : IAgentConsole, IDisposable
{
    #region Fields
    private readonly StringWriter output = new StringWriter();
    private readonly StringWriter errorOutput = new StringWriter();
    #endregion

    #region Properties
    public TextWriter Output
    {
        get
        {
            return output;
        }
    }

    public TextWriter ErrorOutput
    {
        get
        {
            return errorOutput;
        }
    }

    public string OutputText
    {
        get
        {
            return output.ToString();
        }
    }

    public string ErrorText
    {
        get
        {
            return errorOutput.ToString();
        }
    }
    #endregion

    #region Interface Implementations
    void IDisposable.Dispose()
    {
        output.Dispose();
        errorOutput.Dispose();
    }
    #endregion
}
