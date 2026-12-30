namespace Bastion.Core.Interfaces;

/// <summary>
/// Asks Windows to delete a file the next time it restarts, for a file another program has
/// open now.
/// </summary>
public interface IRestartDeleter
{
    /// <summary>
    /// Schedules the file for deletion at restart and returns true, or returns false when it
    /// cannot, for example because Bastion is not running elevated.
    /// </summary>
    public bool ScheduleDelete(string path);
}
