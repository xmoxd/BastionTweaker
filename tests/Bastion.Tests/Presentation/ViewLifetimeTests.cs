using Bastion.Presentation.Services;
using Bastion.Tests.Doubles;

namespace Bastion.Tests.Presentation;

/// <summary>
/// Background work that updates the screen: it starts only while the view is shown, is
/// cancelled when the view goes or shows something else, and its result is applied on the
/// UI thread only if the view still shows what the work was for.
/// </summary>
public sealed class ViewLifetimeTests
{
    #region Public Methods
    [Fact]
    public async Task AResultIsAppliedWhileTheViewIsShownAsync()
    {
        ViewLifetime lifetime = new ViewLifetime(new ImmediateUiDispatcher());
        lifetime.Start();
        string? shown = null;

        bool applied = await lifetime.RunAsync(token => Task.FromResult("icon"), value => shown = value);

        Assert.True(applied);
        Assert.Equal("icon", shown);
    }

    [Fact]
    public async Task NothingRunsBeforeTheViewIsShownAsync()
    {
        ViewLifetime lifetime = new ViewLifetime(new ImmediateUiDispatcher());
        bool ran = false;

        bool applied = await lifetime.RunAsync(token => { ran = true; return Task.FromResult(1); }, value => { });

        Assert.False(applied);
        Assert.False(ran);
        Assert.False(lifetime.IsAlive);
    }

    [Fact]
    public async Task WorkIsCancelledAndItsResultDroppedWhenTheViewGoesAsync()
    {
        ViewLifetime lifetime = new ViewLifetime(new ImmediateUiDispatcher());
        lifetime.Start();
        TaskCompletionSource<string> loading = new TaskCompletionSource<string>(TaskCreationOptions.RunContinuationsAsynchronously);
        CancellationToken seen = CancellationToken.None;
        bool shown = false;

        Task<bool> running = lifetime.RunAsync(token => { seen = token; return loading.Task; }, value => shown = true);
        lifetime.Stop();
        loading.SetResult("late icon");

        Assert.False(await running);
        Assert.True(seen.IsCancellationRequested);
        Assert.False(shown);
    }

    [Fact]
    public async Task WorkThatStopsOnItsCancellationIsNotAFailureAsync()
    {
        ViewLifetime lifetime = new ViewLifetime(new ImmediateUiDispatcher());
        lifetime.Start();

        Task<bool> running = lifetime.RunAsync(async token => { await Task.Delay(Timeout.Infinite, token); return 1; }, value => { });
        lifetime.Stop();

        Assert.False(await running);
    }

    [Fact]
    public async Task ARecycledRowDropsTheIconOfItsEarlierItemAsync()
    {
        ViewLifetime lifetime = new ViewLifetime(new ImmediateUiDispatcher());
        lifetime.Start();
        TaskCompletionSource<string> first = new TaskCompletionSource<string>(TaskCreationOptions.RunContinuationsAsynchronously);
        List<string> shown = [];

        Task<bool> earlier = lifetime.RunAsync(token => first.Task, shown.Add);
        lifetime.Restart();
        bool later = await lifetime.RunAsync(token => Task.FromResult("second"), shown.Add);
        first.SetResult("first");

        Assert.False(await earlier);
        Assert.True(later);
        Assert.Equal(["second"], shown);
        Assert.True(lifetime.IsAlive);
    }

    [Fact]
    public void RestartDoesNothingWhileTheViewIsOffScreen()
    {
        ViewLifetime lifetime = new ViewLifetime(new ImmediateUiDispatcher());

        lifetime.Restart();

        Assert.False(lifetime.IsAlive);
    }

    [Fact]
    public void AChangeFromAnotherThreadIsAppliedOnTheUiThread()
    {
        ImmediateUiDispatcher dispatcher = new ImmediateUiDispatcher();
        ViewLifetime lifetime = new ViewLifetime(dispatcher);
        lifetime.Start();
        dispatcher.HasThreadAccess = false;
        int applied = 0;

        Assert.True(lifetime.Post(() => applied++));
        Assert.Equal(0, applied);

        dispatcher.RunQueued();
        Assert.Equal(1, applied);
    }

    [Fact]
    public void AChangeQueuedBeforeTheViewWentIsDropped()
    {
        ImmediateUiDispatcher dispatcher = new ImmediateUiDispatcher();
        ViewLifetime lifetime = new ViewLifetime(dispatcher);
        lifetime.Start();
        dispatcher.HasThreadAccess = false;
        int applied = 0;

        lifetime.Post(() => applied++);
        lifetime.Stop();
        dispatcher.RunQueued();

        Assert.Equal(0, applied);
        Assert.False(lifetime.Post(() => applied++));
    }

    [Fact]
    public async Task AnyOtherFailureIsTheCallersToHandleAsync()
    {
        ViewLifetime lifetime = new ViewLifetime(new ImmediateUiDispatcher());
        lifetime.Start();

        await Assert.ThrowsAsync<IOException>(() => lifetime.RunAsync<int>(token => throw new IOException("unreadable"), value => { }));
    }
    #endregion
}
