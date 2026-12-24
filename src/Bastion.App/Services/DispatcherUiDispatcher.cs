using Bastion.Presentation.Interfaces;
using Microsoft.UI.Dispatching;

namespace Bastion.App.Services;

/// <summary>
/// The window's UI thread. Until the window exists, and after it has closed, nothing is
/// posted: there is nothing on screen to update.
/// </summary>
public sealed class DispatcherUiDispatcher : IUiDispatcher
{
    #region Fields
    private DispatcherQueue? queue;
    #endregion

    #region Properties
    public bool HasThreadAccess
    {
        get
        {
            return queue?.HasThreadAccess ?? false;
        }
    }
    #endregion

    #region Public Methods
    public void Attach(DispatcherQueue uiQueue)
    {
        queue = uiQueue;
    }

    public void Detach()
    {
        queue = null;
    }

    public bool Post(Action action)
    {
        DispatcherQueue? current = queue;

        if (current == null)
            return false;

        if (current.HasThreadAccess)
        {
            action();
            return true;
        }

        return current.TryEnqueue(() => action());
    }
    #endregion
}
