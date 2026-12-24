using Bastion.Agent.Enums;
using Bastion.Agent.Interfaces;
using Bastion.Agent.Serialization;
using Bastion.Core.Interfaces;
using Bastion.Core.Models;

namespace Bastion.Agent.Commands;

/// <summary>
/// "journal list": prints past clean runs, newest first, as a JSON array of summaries.
/// The full record of each run stays in the journal folder of Bastion's data folder.
/// </summary>
public sealed class JournalCommand : IAgentCommand
{
    #region Constants
    private const string ListAction = "list";
    private const string UsageMessage = "Use: journal list";
    #endregion

    #region Fields
    private readonly ICleanJournal journal;
    private readonly IAgentConsole console;
    #endregion

    #region Properties
    public string Name
    {
        get
        {
            return "journal";
        }
    }

    public string Description
    {
        get
        {
            return "list  Print past clean runs, newest first, as JSON.";
        }
    }

    public bool RequiresElevation
    {
        get
        {
            return false;
        }
    }
    #endregion

    public JournalCommand(ICleanJournal journal, IAgentConsole console)
    {
        this.journal = journal;
        this.console = console;
    }

    #region Public Methods
    public Task<AgentExitCode> ExecuteAsync(IReadOnlyList<string> arguments, CancellationToken cancellationToken)
    {
        if (arguments.Count != 1 || !string.Equals(arguments[0], ListAction, StringComparison.OrdinalIgnoreCase))
        {
            console.ErrorOutput.WriteLine(UsageMessage);
            return Task.FromResult(AgentExitCode.UsageError);
        }

        List<CleanRunSummary> summaries = journal.ReadAll().Select(CleanRunSummary.From).ToList();
        console.Output.WriteLine(AgentJson.Serialize(summaries, AgentJsonContext.Default.ListCleanRunSummary));
        return Task.FromResult(AgentExitCode.Success);
    }
    #endregion
}
