namespace Bastion.Agent.Interfaces;

/// <summary>
/// Starts the agent again with administrator rights, for a command that needs them.
/// Tests substitute a double so no consent prompt appears.
/// </summary>
public interface IElevatedRelauncher
{
    /// <summary>
    /// Runs the agent elevated with the given arguments and waits for it. Returns its exit
    /// code, or null when the user declined the consent prompt.
    /// </summary>
    public Task<int?> RelaunchElevatedAsync(IReadOnlyList<string> arguments, CancellationToken cancellationToken);
}
