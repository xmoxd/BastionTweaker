using Bastion.Agent.Enums;
using Bastion.Agent.Interfaces;
using Bastion.Core.Interfaces;
using Bastion.Core.Services;

namespace Bastion.Agent.Commands;

/// <summary>
/// "refresh-tasks": what the setup program runs after an upgrade, once the folder's
/// access list is in place. Writes again only the scheduled tasks that already exist, from
/// this build's definition, so they start the programs this build installed. A task that
/// did not exist is not created.
/// </summary>
public sealed class RefreshTasksCommand : IAgentCommand
{
    #region Constants
    private const string UsageMessage = "Use: refresh-tasks";
    private const string NotInstalledMessage = "Run refresh-tasks from the installed copy of Bastion Tweaker.";
    private const string DoneMessage = "The scheduled tasks that existed were written again.";
    #endregion

    #region Fields
    private readonly IInstallLocation installLocation;
    private readonly AutoScanManager autoScanManager;
    private readonly IAgentConsole console;
    #endregion

    #region Properties
    public string Name
    {
        get
        {
            return "refresh-tasks";
        }
    }

    public string Description
    {
        get
        {
            return "Write the scheduled tasks that exist again after an upgrade. Installed copy only.";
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

    public RefreshTasksCommand(IInstallLocation installLocation, AutoScanManager autoScanManager, IAgentConsole console)
    {
        this.installLocation = installLocation;
        this.autoScanManager = autoScanManager;
        this.console = console;
    }

    #region Public Methods
    public Task<AgentExitCode> ExecuteAsync(IReadOnlyList<string> arguments, CancellationToken cancellationToken)
    {
        if (arguments.Count != 0)
        {
            console.ErrorOutput.WriteLine(UsageMessage);
            return Task.FromResult(AgentExitCode.UsageError);
        }

        if (!installLocation.IsRunningInstalled())
        {
            console.ErrorOutput.WriteLine(NotInstalledMessage);
            return Task.FromResult(AgentExitCode.CommandFailed);
        }

        autoScanManager.RefreshTasks();
        console.Output.WriteLine(DoneMessage);
        return Task.FromResult(AgentExitCode.Success);
    }
    #endregion
}
