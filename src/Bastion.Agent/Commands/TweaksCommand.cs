using System.Globalization;
using Bastion.Agent.Enums;
using Bastion.Agent.Interfaces;
using Bastion.Core.Enums;
using Bastion.Core.Models;
using Bastion.Core.Services;

namespace Bastion.Agent.Commands;

/// <summary>
/// "tweaks list|on &lt;id&gt;|off &lt;id&gt;": the tweaks from the command line. The app applies
/// tweaks in its own process; this command is for the command line only.
/// </summary>
public sealed class TweaksCommand : IAgentCommand
{
    #region Constants
    private const string ListAction = "list";
    private const string OnAction = "on";
    private const string OffAction = "off";
    private const string UsageMessage = "Use: tweaks list | tweaks on <id> | tweaks off <id>";
    #endregion

    #region Fields
    private readonly TweakManager tweakManager;
    private readonly IAgentConsole console;
    #endregion

    #region Properties
    public string Name
    {
        get
        {
            return "tweaks";
        }
    }

    public string Description
    {
        get
        {
            return "list | on <id> | off <id>  List the tweaks offered here, or turn one on or back off.";
        }
    }

    public bool RequiresElevation
    {
        get
        {
            return true;
        }
    }
    #endregion

    public TweaksCommand(TweakManager tweakManager, IAgentConsole console)
    {
        this.tweakManager = tweakManager;
        this.console = console;
    }

    #region Public Methods
    public async Task<AgentExitCode> ExecuteAsync(IReadOnlyList<string> arguments, CancellationToken cancellationToken)
    {
        if (arguments.Count == 1 && string.Equals(arguments[0], ListAction, StringComparison.OrdinalIgnoreCase))
        {
            foreach (TweakStatus status in await tweakManager.ReadAllAsync(cancellationToken))
                console.Output.WriteLine(string.Create(CultureInfo.InvariantCulture, $"{status.Definition.Id}\t{status.State}\t{status.Definition.Risk}"));

            return AgentExitCode.Success;
        }

        if (arguments.Count != 2)
        {
            console.ErrorOutput.WriteLine(UsageMessage);
            return AgentExitCode.UsageError;
        }

        TweakChangeResult result;

        if (string.Equals(arguments[0], OnAction, StringComparison.OrdinalIgnoreCase))
        {
            result = await tweakManager.TurnOnAsync(arguments[1], cancellationToken);
        }
        else if (string.Equals(arguments[0], OffAction, StringComparison.OrdinalIgnoreCase))
        {
            result = await tweakManager.TurnOffAsync(arguments[1], cancellationToken);
        }
        else
        {
            console.ErrorOutput.WriteLine(UsageMessage);
            return AgentExitCode.UsageError;
        }

        console.Output.WriteLine(result.ToString());
        return result is TweakChangeResult.Changed or TweakChangeResult.Unchanged ? AgentExitCode.Success : AgentExitCode.CommandFailed;
    }
    #endregion
}
