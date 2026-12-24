using Bastion.Presentation.Interfaces;

namespace Bastion.Tests.Doubles;

/// <summary>
/// A UI thread for tests: work posted from another thread waits until the test runs it,
/// as the window's queue would.
/// </summary>
public sealed class ImmediateUiDispatcher : IUiDispatcher
{
    #region Fields
    private readonly Queue<Action> queued = [];
    #endregion

    #region Properties
    public bool HasThreadAccess { get; set; } = true;
    #endregion

    #region Public Methods
    public bool Post(Action action)
    {
        if (HasThreadAccess)
        {
            action();
        }
        else
        {
            queued.Enqueue(action);
        }

        return true;
    }

    public void RunQueued()
    {
        while (queued.Count > 0)
            queued.Dequeue()();
    }
    #endregion
}
