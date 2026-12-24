namespace Bastion.Presentation.Interfaces;

/// <summary>
/// The UI thread, for work that finished elsewhere and must update what is on screen.
/// </summary>
public interface IUiDispatcher
{
    public bool HasThreadAccess { get; }

    /// <summary>
    /// Runs the action on the UI thread: at once when already on it, otherwise queued.
    /// Returns false when the UI thread is gone, as while the app closes.
    /// </summary>
    public bool Post(Action action);
}
