namespace Bastion.Core.Interfaces;

/// <summary>
/// Program Files\Bastion Tweaker, where Bastion is installed for all users and the only
/// place automatic scans and the sign-in task start it from.
/// </summary>
public interface IInstallLocation
{
    public string InstalledFolder { get; }

    /// <summary>
    /// True when the installed folder holds the agent and only administrators and SYSTEM
    /// can write to it.
    /// </summary>
    public bool IsInstalled();

    /// <summary>
    /// True when this process runs from the installed folder, resolved as Windows resolves
    /// it, so a link to the installed folder does not count.
    /// </summary>
    public bool IsRunningInstalled();

    /// <summary>
    /// Null when the installed agent matches the file list this build was made with;
    /// otherwise why it does not.
    /// </summary>
    public string? FindAgentProblem();
}
