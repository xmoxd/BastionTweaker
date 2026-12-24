namespace Bastion.Core.Interfaces;

/// <summary>
/// Counts the processes running on the machine.
/// </summary>
public interface IProcessCounter
{
    public int CountProcesses();
}
