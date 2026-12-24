using Bastion.Agent.Enums;
using Bastion.Agent.Interfaces;
using Bastion.Core.Interfaces;
using Bastion.Windows.Install;

namespace Bastion.Agent.Commands;

/// <summary>
/// "check-install": what the setup program runs after copying the files. Passes only from
/// the installed copy, when the folder, everything in it and its owner let only
/// administrators and SYSTEM change them and nothing inside is a link.
/// </summary>
public sealed class CheckInstallCommand : IAgentCommand
{
    #region Constants
    private const string UsageMessage = "Use: check-install";
    private const string NotInstalledMessage = "Run check-install from the installed copy of Bastion Tweaker.";
    #endregion

    #region Fields
    private readonly IInstallLocation installLocation;
    private readonly IAgentConsole console;
    #endregion

    #region Properties
    public string Name
    {
        get
        {
            return "check-install";
        }
    }

    public string Description
    {
        get
        {
            return "Check that only administrators and SYSTEM can change the installed folder. Installed copy only.";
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

    public CheckInstallCommand(IInstallLocation installLocation, IAgentConsole console)
    {
        this.installLocation = installLocation;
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

        string? problem = InstalledFolderCheck.FindProblem(installLocation.InstalledFolder);

        if (problem != null)
        {
            console.ErrorOutput.WriteLine(problem);
            return Task.FromResult(AgentExitCode.CommandFailed);
        }

        console.Output.WriteLine($"{installLocation.InstalledFolder} lets only administrators and SYSTEM change it.");
        return Task.FromResult(AgentExitCode.Success);
    }
    #endregion
}
