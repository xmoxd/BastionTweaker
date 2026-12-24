using Bastion.Presentation.Interfaces;

namespace Bastion.Presentation.Services;

/// <summary>
/// The one way background work updates something on screen. Work starts only while the
/// view is shown, is cancelled when the view goes or shows something else, and its result
/// is applied on the UI thread only if the view is still showing what the work was for.
///
/// Flow: Start -> RunAsync(work) -> result -> UI thread -> still the same view? -> apply
///                Stop or Restart  -> work cancelled, any late result dropped
/// </summary>
public sealed class ViewLifetime
{
    #region Fields
    private readonly IUiDispatcher dispatcher;
    private volatile CancellationTokenSource? current;
    #endregion

    #region Properties
    /// <summary>
    /// True between <see cref="Start"/> and <see cref="Stop"/>.
    /// </summary>
    public bool IsAlive
    {
        get
        {
            return current != null;
        }
    }
    #endregion

    public ViewLifetime(IUiDispatcher dispatcher)
    {
        this.dispatcher = dispatcher;
    }

    #region Public Methods
    /// <summary>
    /// The view is on screen. Called on the UI thread.
    /// </summary>
    public void Start()
    {
        current ??= new CancellationTokenSource();
    }

    /// <summary>
    /// The view has gone: work still running is cancelled and its result is dropped.
    /// Called on the UI thread.
    /// </summary>
    public void Stop()
    {
        CancellationTokenSource? stopping = current;
        current = null;

        if (stopping == null)
            return;

        stopping.Cancel();
        stopping.Dispose();
    }

    /// <summary>
    /// The view now shows something else, such as a recycled row given another item: the
    /// earlier work is cancelled and new work may start. Does nothing while stopped.
    /// </summary>
    public void Restart()
    {
        if (current == null)
            return;

        Stop();
        Start();
    }

    /// <summary>
    /// Runs the work and applies its result. False when the view had gone, the work was
    /// cancelled, or the result was dropped; true when it was applied, or handed to the
    /// UI thread to apply if the view is still the same then. Any other failure of the
    /// work is the caller's to handle.
    /// </summary>
    public async Task<bool> RunAsync<T>(Func<CancellationToken, Task<T>> work, Action<T> apply)
    {
        CancellationTokenSource? owner = current;

        if (owner == null)
            return false;

        CancellationToken token = owner.Token;
        T result;

        try
        {
            result = await work(token);
        }
        catch (OperationCanceledException) when (token.IsCancellationRequested)
        {
            return false;
        }

        return Apply(owner, () => apply(result));
    }

    /// <summary>
    /// Applies a change from any thread, on the UI thread, if the view is still the same.
    /// </summary>
    public bool Post(Action apply)
    {
        CancellationTokenSource? owner = current;
        return owner != null && Apply(owner, apply);
    }
    #endregion

    #region Private Methods
    private bool Apply(CancellationTokenSource owner, Action apply)
    {
        if (!dispatcher.HasThreadAccess)
            return dispatcher.Post(() => ApplyIfCurrent(owner, apply));

        return ApplyIfCurrent(owner, apply);
    }

    private bool ApplyIfCurrent(CancellationTokenSource owner, Action apply)
    {
        if (!ReferenceEquals(current, owner))
            return false;

        apply();
        return true;
    }
    #endregion
}
