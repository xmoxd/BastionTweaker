namespace Bastion.Core.Interfaces;

/// <summary>
/// Asks a program to close the way closing its window does. It never ends a process.
/// </summary>
public interface IAppCloser
{
    public bool AskToClose(int processId);
}
