namespace Bastion.Tests.Doubles;

/// <summary>
/// Holds posted work until the test runs it, the way a window's dispatcher runs it only
/// after the current input has been handled.
/// </summary>
public sealed class QueuedSynchronizationContext : SynchronizationContext
{
    #region Fields
    private readonly Queue<(SendOrPostCallback Callback, object? State)> queue = new Queue<(SendOrPostCallback Callback, object? State)>();
    #endregion

    #region Properties
    public int Waiting
    {
        get
        {
            return queue.Count;
        }
    }
    #endregion

    #region Public Methods
    public void RunAll()
    {
        while (queue.Count > 0)
        {
            (SendOrPostCallback callback, object? state) = queue.Dequeue();
            callback(state);
        }
    }
    #endregion

    #region Override Methods
    public override void Post(SendOrPostCallback d, object? state)
    {
        queue.Enqueue((d, state));
    }
    #endregion
}
