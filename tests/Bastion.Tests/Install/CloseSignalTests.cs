using System.Security.AccessControl;
using Bastion.Windows.Install;
using Bastion.Windows.Security;

namespace Bastion.Tests.Install;

/// <summary>
/// The close request the setup program sends: only administrators and SYSTEM can set it,
/// it carries nothing but the request, and a listener ignores an event someone else made.
/// Each test uses a name of its own, so a running Bastion is never asked to close.
/// </summary>
public sealed class CloseSignalTests
{
    #region Fields
    private readonly string name = $@"Global\BastionTweaker-Test-{Guid.NewGuid():N}";
    #endregion

    #region Public Methods
    [Fact]
    public void AProgramWithNormalRightsCannotSendIt()
    {
        if (new ElevationService().IsProcessElevated())
            Assert.Skip("Needs a run without administrator rights.");

        int requests = 0;
        using CloseSignal? signal = CloseSignal.Listen(name, () => Interlocked.Increment(ref requests));

        Assert.NotNull(signal);
        Assert.False(CloseSignal.Send(name));
        Assert.False(CloseSignal.Reset(name));
        Thread.Sleep(200);
        Assert.Equal(0, requests);
    }

    [Fact]
    public void AnAdministratorSendsItAndTheListenerIsAskedOnce()
    {
        if (!new ElevationService().IsProcessElevated())
            Assert.Skip("Needs an elevated run: only administrators and SYSTEM can send it.");

        using ManualResetEventSlim asked = new ManualResetEventSlim();
        int requests = 0;
        using CloseSignal? signal = CloseSignal.Listen(name, () =>
        {
            Interlocked.Increment(ref requests);
            asked.Set();
        });

        Assert.NotNull(signal);
        Assert.True(CloseSignal.Send(name));
        Assert.True(asked.Wait(TimeSpan.FromSeconds(10), TestContext.Current.CancellationToken));
        Assert.True(CloseSignal.Send(name));
        Thread.Sleep(200);
        Assert.Equal(1, requests);
        Assert.True(CloseSignal.Reset(name));
    }

    [Fact]
    public void WithNoListenerSendingDoesNothing()
    {
        Assert.False(CloseSignal.Send(name));
    }

    [Fact]
    public void AnEventSomeoneElseMadeFirstIsNotListenedTo()
    {
        if (new ElevationService().IsProcessElevated())
            Assert.Skip("Needs a run without administrator rights, whose events are owned by the user.");

        // Made the plain way, owned by this user, who could then send it at will.
        using EventWaitHandle squatted = new EventWaitHandle(false, EventResetMode.ManualReset, name);

        using CloseSignal? signal = CloseSignal.Listen(name, () => { });

        Assert.Null(signal);
    }

    [Fact]
    public void ItsAccessListLetsOnlyAdministratorsAndSystemSendIt()
    {
        Assert.Null(CloseSignal.FindProblem(new RawSecurityDescriptor("O:BA" + CloseSignal.AccessList)));
        Assert.Null(CloseSignal.FindProblem(new RawSecurityDescriptor("O:SY" + CloseSignal.AccessList)));
    }

    [Theory]
    [InlineData("O:BUD:P(A;;0x1F0003;;;BA)")]
    [InlineData("O:BAD:P(A;;0x1F0003;;;BA)(A;;0x0002;;;BU)")]
    [InlineData("O:BAD:P(A;;0x1F0003;;;BA)(A;;0x00040000;;;AU)")]
    [InlineData("O:BAD:P(A;;GA;;;WD)")]
    [InlineData("O:BAD:P(A;;GW;;;IU)")]
    [InlineData("O:BA")]
    public void AnEventOthersCouldSendOrChangeIsRefused(string descriptor)
    {
        Assert.NotNull(CloseSignal.FindProblem(new RawSecurityDescriptor(descriptor)));
    }
    #endregion
}
