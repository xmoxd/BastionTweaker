using Bastion.Core.Models;

namespace Bastion.Core.Interfaces;

/// <summary>
/// Reports the window in front as it changes, from Windows' own events. It uses no polling;
/// it runs nothing inside other programs.
/// </summary>
public interface IForegroundWatcher : IDisposable
{
    public event EventHandler<ForegroundWindow>? Changed;

    /// <summary>
    /// Starts watching. While the window in front belongs to a process the filter accepts,
    /// the watcher also reports when that window changes size, so a game that goes full
    /// screen after it appears is noticed.
    /// </summary>
    public void StartWatching(Func<int, bool> followSize);

    public void StopWatching();
}
