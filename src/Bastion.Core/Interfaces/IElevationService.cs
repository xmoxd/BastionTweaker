namespace Bastion.Core.Interfaces;

/// <summary>
/// Tells whether the current process runs with administrator rights, so callers
/// can decide between doing work in-process and handing it to the agent.
/// </summary>
public interface IElevationService
{
    /// <summary>
    /// Returns true when the current process token is elevated.
    /// </summary>
    public bool IsProcessElevated();
}
