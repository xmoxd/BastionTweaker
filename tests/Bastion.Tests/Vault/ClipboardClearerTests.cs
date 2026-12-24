using Bastion.Vault.Interfaces;
using Bastion.Vault.Services;
using Bastion.Tests.Doubles;

namespace Bastion.Tests.Vault;

/// <summary>
/// A copied secret is cleared after the set time, and only if it is still what the
/// clipboard holds.
/// </summary>
public sealed class ClipboardClearerTests
{
    #region Public Methods
    [Fact]
    public void ACopiedSecretIsClearedAfterTheSetTime()
    {
        FixedTimeProvider time = new FixedTimeProvider(new DateTimeOffset(2026, 12, 20, 9, 0, 0, TimeSpan.Zero)) { ManualTimers = true };
        FakeClipboard clipboard = new FakeClipboard();
        using ClipboardClearer clearer = new ClipboardClearer(clipboard, time);

        clearer.Copy("fake-secret", ClipboardClearer.DefaultClearAfter);
        time.Advance(TimeSpan.FromSeconds(29));
        Assert.Equal("fake-secret", clipboard.Text);
        Assert.True(clearer.IsHoldingSecret);

        time.Advance(TimeSpan.FromSeconds(1));
        Assert.Null(clipboard.Text);
        Assert.False(clearer.IsHoldingSecret);
        Assert.True(clipboard.MarkedPrivate);
    }

    [Fact]
    public void SomethingElseCopiedSinceIsLeftAlone()
    {
        FixedTimeProvider time = new FixedTimeProvider(new DateTimeOffset(2026, 12, 20, 9, 0, 0, TimeSpan.Zero)) { ManualTimers = true };
        FakeClipboard clipboard = new FakeClipboard();
        using ClipboardClearer clearer = new ClipboardClearer(clipboard, time);

        clearer.Copy("fake-secret", TimeSpan.FromSeconds(30));
        clipboard.CopyFromAnotherProgram("shopping list");
        time.Advance(TimeSpan.FromMinutes(1));
        clearer.ClearNow();

        Assert.Equal("shopping list", clipboard.Text);
    }

    [Fact]
    public void ANewCopyRestartsTheTimeAndLockingClearsAtOnce()
    {
        FixedTimeProvider time = new FixedTimeProvider(new DateTimeOffset(2026, 12, 20, 9, 0, 0, TimeSpan.Zero)) { ManualTimers = true };
        FakeClipboard clipboard = new FakeClipboard();
        using ClipboardClearer clearer = new ClipboardClearer(clipboard, time);

        clearer.Copy("first", TimeSpan.FromSeconds(30));
        time.Advance(TimeSpan.FromSeconds(20));
        clearer.Copy("second", TimeSpan.FromSeconds(30));
        time.Advance(TimeSpan.FromSeconds(20));
        Assert.Equal("second", clipboard.Text);

        clearer.ClearNow();
        Assert.Null(clipboard.Text);
    }
    #endregion
}
