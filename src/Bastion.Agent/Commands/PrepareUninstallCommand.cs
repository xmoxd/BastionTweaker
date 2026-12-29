using Bastion.Agent.Enums;
using Bastion.Agent.Interfaces;
using Bastion.Core.Interfaces;
using Bastion.Core.Services;

namespace Bastion.Agent.Commands;

/// <summary>
/// "prepare-uninstall": what the uninstaller runs before it removes the files. Removes the
/// scheduled tasks, everyone's Start when I sign in task among them, and turns automatic
/// scans and Automatic game sessions off. The data in
/// %ProgramData%\Bastion Tweaker is left to the uninstaller's question.
/// </summary>
public sealed class PrepareUninstallCommand : IAgentCommand
{
    #region Constants
    private const string UsageMessage = "Use: prepare-uninstall";
    private const string NotInstalledMessage = "Run prepare-uninstall from the installed copy of Bastion Tweaker.";
    private const string DoneMessage = "The scheduled tasks were removed.";
    #endregion

    #region Fields
    private readonly IInstallLocation installLocation;
    private readonly AutoScanManager autoScanManager;
    private readonly ISignInStart signInStart;
    private readonly IAgentConsole console;
    #endregion

    #region Properties
    public string Name
    {
        get
        {
            return "prepare-uninstall";
        }
    }

    public string Description
    {
        get
        {
            return "Remove the scheduled tasks before uninstalling. Installed copy only.";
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

    public PrepareUninstallCommand(IInstallLocation installLocation, AutoScanManager autoScanManager, ISignInStart signInStart, IAgentConsole console)
    {
        this.installLocation = installLocation;
        this.autoScanManager = autoScanManager;
        this.signInStart = signInStart;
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

        autoScanManager.RemoveAll();
        signInStart.RemoveForEveryone();
        console.Output.WriteLine(DoneMessage);
        return Task.FromResult(AgentExitCode.Success);
    }
    #endregion
}
