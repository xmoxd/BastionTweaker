using Bastion.Agent.Enums;
using Bastion.Agent.Hosting;
using Bastion.Agent.Interfaces;
using Bastion.Core.Interfaces;
using Bastion.Tests.Doubles;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Hosting;

namespace Bastion.Tests.Agent;

/// <summary>
/// The agent workflow, run through the same host composition as the real process:
/// parse the command line, pick a command, relaunch elevated when the command needs it,
/// run it, report an exit code.
/// </summary>
public sealed class AgentWorkflowTests
{
    #region Constants
    private const string TestCommandName = "test-command";
    #endregion

    #region Public Methods
    [Fact]
    public async Task RunningWithoutArgumentsPrintsUsageAndSucceedsAsync()
    {
        using StringAgentConsole console = new StringAgentConsole();

        AgentExitCode exitCode = await RunAgentAsync([], console, new FixedElevationService(false), null);

        Assert.Equal(AgentExitCode.Success, exitCode);
        Assert.Contains("Usage:", console.OutputText, StringComparison.Ordinal);
        Assert.Empty(console.ErrorText);
    }

    [Fact]
    public async Task RunningAnUnknownCommandReportsAUsageErrorAsync()
    {
        using StringAgentConsole console = new StringAgentConsole();

        AgentExitCode exitCode = await RunAgentAsync(["no-such-command"], console, new FixedElevationService(true), null);

        Assert.Equal(AgentExitCode.UsageError, exitCode);
        Assert.Contains("no-such-command", console.ErrorText, StringComparison.Ordinal);
    }

    [Fact]
    public async Task ACommandThatNeedsElevationIsRelaunchedElevatedAndNotRunInProcessAsync()
    {
        using StringAgentConsole console = new StringAgentConsole();
        RecordingAgentCommand command = new RecordingAgentCommand(TestCommandName, AgentExitCode.Success, null);
        RecordingRelauncher relauncher = new RecordingRelauncher((int)AgentExitCode.CommandFailed);

        AgentExitCode exitCode = await RunAgentAsync([TestCommandName, "first"], console, new FixedElevationService(false), command, relauncher);

        Assert.Equal(AgentExitCode.CommandFailed, exitCode);
        Assert.Equal(0, command.ExecutionCount);
        Assert.Equal(1, relauncher.RelaunchCount);
        Assert.Equal([AgentApplication.RelaunchedMarker, TestCommandName, "first"], relauncher.ReceivedArguments);
    }

    [Fact]
    public async Task DecliningElevationReportsNotElevatedAsync()
    {
        using StringAgentConsole console = new StringAgentConsole();
        RecordingAgentCommand command = new RecordingAgentCommand(TestCommandName, AgentExitCode.Success, null);

        AgentExitCode exitCode = await RunAgentAsync([TestCommandName], console, new FixedElevationService(false), command, new RecordingRelauncher(null));

        Assert.Equal(AgentExitCode.NotElevated, exitCode);
        Assert.Equal(0, command.ExecutionCount);
        Assert.Contains("declined", console.ErrorText, StringComparison.Ordinal);
    }

    [Fact]
    public async Task AnElevatedCopyThatIsStillNotElevatedRefusesInsteadOfRelaunchingAgainAsync()
    {
        using StringAgentConsole console = new StringAgentConsole();
        RecordingAgentCommand command = new RecordingAgentCommand(TestCommandName, AgentExitCode.Success, null);
        RecordingRelauncher relauncher = new RecordingRelauncher(0);

        AgentExitCode exitCode = await RunAgentAsync([AgentApplication.RelaunchedMarker, TestCommandName], console, new FixedElevationService(false), command, relauncher);

        Assert.Equal(AgentExitCode.NotElevated, exitCode);
        Assert.Equal(0, relauncher.RelaunchCount);
        Assert.Equal(0, command.ExecutionCount);
    }

    [Fact]
    public async Task AnElevatedCopyRunsTheCommandWithoutTheMarkerAsync()
    {
        using StringAgentConsole console = new StringAgentConsole();
        RecordingAgentCommand command = new RecordingAgentCommand(TestCommandName, AgentExitCode.Success, null);

        AgentExitCode exitCode = await RunAgentAsync([AgentApplication.RelaunchedMarker, TestCommandName, "first"], console, new FixedElevationService(true), command, new RecordingRelauncher(0));

        Assert.Equal(AgentExitCode.Success, exitCode);
        Assert.Equal(["first"], command.ReceivedArguments);
    }

    [Fact]
    public async Task ACommandThatDoesNotNeedElevationRunsAsIsAsync()
    {
        using StringAgentConsole console = new StringAgentConsole();
        RecordingAgentCommand command = new RecordingAgentCommand(TestCommandName, AgentExitCode.Success, null, false);
        RecordingRelauncher relauncher = new RecordingRelauncher(0);

        AgentExitCode exitCode = await RunAgentAsync([TestCommandName], console, new FixedElevationService(false), command, relauncher);

        Assert.Equal(AgentExitCode.Success, exitCode);
        Assert.Equal(1, command.ExecutionCount);
        Assert.Equal(0, relauncher.RelaunchCount);
    }

    [Fact]
    public async Task RunningACommandWhenElevatedPassesTheRemainingArgumentsAsync()
    {
        using StringAgentConsole console = new StringAgentConsole();
        RecordingAgentCommand command = new RecordingAgentCommand(TestCommandName, AgentExitCode.Success, null);

        AgentExitCode exitCode = await RunAgentAsync(["TEST-COMMAND", "first", "second"], console, new FixedElevationService(true), command);

        Assert.Equal(AgentExitCode.Success, exitCode);
        Assert.Equal(1, command.ExecutionCount);
        Assert.Equal(["first", "second"], command.ReceivedArguments);
    }

    [Fact]
    public async Task ACommandThatThrowsIsReportedAsFailedAsync()
    {
        using StringAgentConsole console = new StringAgentConsole();
        RecordingAgentCommand command = new RecordingAgentCommand(TestCommandName, AgentExitCode.Success, new InvalidOperationException("simulated failure"));

        AgentExitCode exitCode = await RunAgentAsync([TestCommandName], console, new FixedElevationService(true), command);

        Assert.Equal(AgentExitCode.CommandFailed, exitCode);
        Assert.Contains("simulated failure", console.ErrorText, StringComparison.Ordinal);
    }
    #endregion

    #region Private Methods
    private static async Task<AgentExitCode> RunAgentAsync(string[] arguments, IAgentConsole console, IElevationService elevationService, IAgentCommand? command)
    {
        return await RunAgentAsync(arguments, console, elevationService, command, new RecordingRelauncher(null));
    }

    private static async Task<AgentExitCode> RunAgentAsync(string[] arguments, IAgentConsole console, IElevationService elevationService, IAgentCommand? command, IElevatedRelauncher relauncher)
    {
        HostApplicationBuilder builder = AgentHostBuilder.Create(arguments);
        builder.Services.Replace(ServiceDescriptor.Singleton(console));
        builder.Services.Replace(ServiceDescriptor.Singleton(elevationService));
        builder.Services.Replace(ServiceDescriptor.Singleton(relauncher));

        if (command != null)
            builder.Services.AddSingleton(command);

        using IHost host = builder.Build();
        AgentApplication application = host.Services.GetRequiredService<AgentApplication>();
        return await application.RunAsync(arguments, TestContext.Current.CancellationToken);
    }
    #endregion
}
