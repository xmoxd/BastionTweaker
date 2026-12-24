using Bastion.Tests.Fixtures;
using Bastion.Windows.Apps;

namespace Bastion.Tests.Apps;

/// <summary>
/// Bastion crashed while the Startup page loaded program icons right after the machine
/// started: the window's thread waited for the shell, handled a message meanwhile, and
/// WinUI ended the app. The shell is now asked only from a pool thread.
/// </summary>
public sealed class ProgramIconReaderTests
{
    #region Constants
    private const uint IconSize = 32;
    #endregion

    #region Public Methods
    [Fact]
    public void TheShellIsNeverAskedFromTheCallersThread()
    {
        int askedOn = 0;
        ApartmentState askedIn = ApartmentState.Unknown;
        int callerThread = 0;
        byte[]? bytes = null;

        ProgramIconReader reader = new ProgramIconReader((path, size, cancellationToken) =>
        {
            askedOn = Environment.CurrentManagedThreadId;
            askedIn = Thread.CurrentThread.GetApartmentState();
            return Task.FromResult<byte[]?>([1, 2, 3]);
        });

        // A window's thread is single-threaded; the caller stands in for it.
        Thread window = new Thread(() =>
        {
            callerThread = Environment.CurrentManagedThreadId;
            bytes = reader.ReadAsync(@"C:\Programs\Contoso\contoso.exe", IconSize, CancellationToken.None).GetAwaiter().GetResult();
        });
        window.SetApartmentState(ApartmentState.STA);
        window.Start();
        window.Join();

        Assert.Equal([1, 2, 3], bytes);
        Assert.NotEqual(0, askedOn);
        Assert.NotEqual(callerThread, askedOn);
        Assert.Equal(ApartmentState.MTA, askedIn);
    }

    [Fact]
    public async Task AMissingProgramHasNoIconAsync()
    {
        using TemporaryFolder folder = new TemporaryFolder();
        ProgramIconReader reader = new ProgramIconReader();

        byte[]? bytes = await reader.ReadAsync(folder.PathOf("fabrikam.exe"), IconSize, TestContext.Current.CancellationToken);

        Assert.Null(bytes);
    }

    [Fact]
    public async Task AStopAsksTheShellNothingAsync()
    {
        bool asked = false;
        ProgramIconReader reader = new ProgramIconReader((path, size, cancellationToken) =>
        {
            asked = true;
            return Task.FromResult<byte[]?>(null);
        });
        using CancellationTokenSource stop = new CancellationTokenSource();
        await stop.CancelAsync();

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => reader.ReadAsync(@"C:\Programs\Contoso\contoso.exe", IconSize, stop.Token));
        Assert.False(asked);
    }
    #endregion
}
