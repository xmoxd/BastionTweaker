using System.Globalization;
using System.Text;
using Bastion.Agent.Enums;
using Bastion.Agent.Interfaces;
using Bastion.Agent.Serialization;
using Bastion.Core.Enums;
using Bastion.Core.Models;
using Bastion.Core.Services;

namespace Bastion.Agent.Commands;

/// <summary>
/// "startup list | set &lt;id&gt; on|off | undo &lt;change id&gt;". The app runs "set" and "undo"
/// through an elevated agent for entries that need administrator rights; the change is
/// journaled here, in the same journal the app reads.
/// </summary>
public sealed class StartupCommand : IAgentCommand
{
    #region Constants
    private const string ListAction = "list";
    private const string ChangesAction = "changes";
    private const string UsageMessage = "Use: startup list | startup changes | startup set <id> on|off | startup undo <change id>";
    #endregion

    #region Static Fields
    private static readonly CompositeFormat resultFormat = CompositeFormat.Parse("{0}: {1}");
    #endregion

    #region Fields
    private readonly StartupManager manager;
    private readonly IAgentConsole console;
    #endregion

    #region Properties
    public string Name
    {
        get
        {
            return StartupManager.AgentCommand;
        }
    }

    public string Description
    {
        get
        {
            return "list | changes | set <id> on|off | undo <change id>  Read startup entries and turn them off or on.";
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

    public StartupCommand(StartupManager manager, IAgentConsole console)
    {
        this.manager = manager;
        this.console = console;
    }

    #region Public Methods
    public async Task<AgentExitCode> ExecuteAsync(IReadOnlyList<string> arguments, CancellationToken cancellationToken)
    {
        string action = arguments.Count > 0 ? arguments[0] : string.Empty;

        if (IsAction(action, ListAction) && arguments.Count == 1)
        {
            console.Output.WriteLine(AgentJson.Serialize(manager.ReadAll().ToList(), AgentJsonContext.Default.ListStartupEntry));
            return AgentExitCode.Success;
        }

        if (IsAction(action, ChangesAction) && arguments.Count == 1)
        {
            console.Output.WriteLine(AgentJson.Serialize(manager.ReadChanges().ToList(), AgentJsonContext.Default.ListStartupChange));
            return AgentExitCode.Success;
        }

        if (IsAction(action, StartupManager.SetAction) && arguments.Count == 3 && TryReadState(arguments[2], out bool enabled))
            return Report(arguments[1], await manager.SetEnabledAsync(arguments[1], enabled, cancellationToken));

        if (IsAction(action, StartupManager.UndoAction) && arguments.Count == 2)
            return Report(arguments[1], await manager.UndoAsync(arguments[1], cancellationToken));

        console.ErrorOutput.WriteLine(UsageMessage);
        return AgentExitCode.UsageError;
    }
    #endregion

    #region Private Methods
    private AgentExitCode Report(string target, StartupChangeResult result)
    {
        console.Output.WriteLine(string.Format(CultureInfo.InvariantCulture, resultFormat, target, result));
        return result == StartupChangeResult.Changed || result == StartupChangeResult.Unchanged ? AgentExitCode.Success : AgentExitCode.CommandFailed;
    }
    #endregion

    #region Static Methods
    private static bool IsAction(string action, string expected)
    {
        return string.Equals(action, expected, StringComparison.OrdinalIgnoreCase);
    }

    private static bool TryReadState(string value, out bool enabled)
    {
        enabled = string.Equals(value, StartupManager.OnValue, StringComparison.OrdinalIgnoreCase);
        return enabled || string.Equals(value, StartupManager.OffValue, StringComparison.OrdinalIgnoreCase);
    }
    #endregion
}
