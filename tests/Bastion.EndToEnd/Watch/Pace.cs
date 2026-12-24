namespace Bastion.EndToEnd.Watch;

/// <summary>
/// How fast the runner acts. In watch mode, the default, every action waits long enough
/// for someone looking at the test machine to follow it; with --fast it only waits for
/// the window to settle.
/// </summary>
public sealed class Pace
{
    #region Constants
    private const int WatchActionMilliseconds = 700;
    private const int FastActionMilliseconds = 120;
    private const int WatchReadMilliseconds = 1500;
    private const int FastReadMilliseconds = 250;
    #endregion

    #region Properties
    public bool IsWatching { get; }
    #endregion

    public Pace(bool isWatching)
    {
        IsWatching = isWatching;
    }

    #region Public Methods
    /// <summary>
    /// The pause before each click or key press.
    /// </summary>
    public void Action()
    {
        Thread.Sleep(IsWatching ? WatchActionMilliseconds : FastActionMilliseconds);
    }

    /// <summary>
    /// The pause after a page or a result appears, long enough to read it.
    /// </summary>
    public void Read()
    {
        Thread.Sleep(IsWatching ? WatchReadMilliseconds : FastReadMilliseconds);
    }
    #endregion
}
