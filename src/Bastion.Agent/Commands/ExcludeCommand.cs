using System.Globalization;
using System.Text;
using Bastion.Agent.Enums;
using Bastion.Agent.Interfaces;
using Bastion.Agent.Serialization;
using Bastion.Core.Interfaces;

namespace Bastion.Agent.Commands;

/// <summary>
/// "exclude add &lt;path&gt;", "exclude remove &lt;path&gt;" and "exclude list": manage the
/// exclusion list kept in Bastion's data folder. Excluded paths never appear in a scan or
/// a plan and are never deleted. Each action prints the list afterwards as JSON.
/// </summary>
public sealed class ExcludeCommand : IAgentCommand
{
    #region Constants
    private const string AddAction = "add";
    private const string RemoveAction = "remove";
    private const string ListAction = "list";
    private const string UsageMessage = "Use: exclude add <path> | exclude remove <path> | exclude list";
    #endregion

    #region Static Fields
    private static readonly CompositeFormat invalidPathFormat = CompositeFormat.Parse("'{0}' is not a valid path.");
    private static readonly CompositeFormat alreadyExcludedFormat = CompositeFormat.Parse("'{0}' was already excluded.");
    private static readonly CompositeFormat notExcludedFormat = CompositeFormat.Parse("'{0}' is not in the exclusion list.");
    #endregion

    #region Fields
    private readonly IExclusionStore store;
    private readonly IAgentConsole console;
    #endregion

    #region Properties
    public string Name
    {
        get
        {
            return "exclude";
        }
    }

    public string Description
    {
        get
        {
            return "add <path> | remove <path> | list  Manage the paths scans and cleans never touch.";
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

    public ExcludeCommand(IExclusionStore store, IAgentConsole console)
    {
        this.store = store;
        this.console = console;
    }

    #region Public Methods
    public Task<AgentExitCode> ExecuteAsync(IReadOnlyList<string> arguments, CancellationToken cancellationToken)
    {
        string action = arguments.Count > 0 ? arguments[0] : string.Empty;

        if (string.Equals(action, ListAction, StringComparison.OrdinalIgnoreCase) && arguments.Count == 1)
            return Task.FromResult(PrintList());

        bool isAdd = string.Equals(action, AddAction, StringComparison.OrdinalIgnoreCase);
        bool isRemove = string.Equals(action, RemoveAction, StringComparison.OrdinalIgnoreCase);

        if ((!isAdd && !isRemove) || arguments.Count != 2)
        {
            console.ErrorOutput.WriteLine(UsageMessage);
            return Task.FromResult(AgentExitCode.UsageError);
        }

        string path = arguments[1];

        if (!StorageOptions.IsValidPath(path))
        {
            console.ErrorOutput.WriteLine(string.Format(CultureInfo.InvariantCulture, invalidPathFormat, path));
            return Task.FromResult(AgentExitCode.UsageError);
        }

        if (isAdd)
        {
            if (!store.Add(path))
                console.ErrorOutput.WriteLine(string.Format(CultureInfo.InvariantCulture, alreadyExcludedFormat, path));

            return Task.FromResult(PrintList());
        }

        if (!store.Remove(path))
        {
            console.ErrorOutput.WriteLine(string.Format(CultureInfo.InvariantCulture, notExcludedFormat, path));
            return Task.FromResult(AgentExitCode.CommandFailed);
        }

        return Task.FromResult(PrintList());
    }
    #endregion

    #region Private Methods
    private AgentExitCode PrintList()
    {
        List<string> paths = store.Load().ToList();
        console.Output.WriteLine(AgentJson.Serialize(paths, AgentJsonContext.Default.ListString));
        return AgentExitCode.Success;
    }
    #endregion
}
