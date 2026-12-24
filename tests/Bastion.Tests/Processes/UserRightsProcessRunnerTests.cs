using Bastion.Core.Models;
using Bastion.Tests.Doubles;
using Bastion.Windows.Processes;

namespace Bastion.Tests.Processes;

/// <summary>
/// Programs that must run with the signed-in user's own rights: when Bastion is not
/// elevated they run as Bastion does; when it is elevated they go to the user-token
/// starter, and if that fails the run fails instead of running elevated. The command line
/// the user-token starter builds splits back into the same arguments.
/// </summary>
public sealed class UserRightsProcessRunnerTests
{
    #region Public Methods
    [Theory]
    [InlineData(false, 1, 0)]
    [InlineData(true, 0, 1)]
    public async Task ElevationDecidesWhichRunnerStartsTheProgramAsync(bool elevated, int ownRightsCalls, int userTokenCalls)
    {
        RecordingProcessRunner ownRights = new RecordingProcessRunner(new ProcessResult());
        RecordingProcessRunner userToken = new RecordingProcessRunner(new ProcessResult());
        UserRightsProcessRunner runner = new UserRightsProcessRunner(new FixedElevationService(elevated), ownRights, userToken);

        await runner.RunAsync(@"C:\Tools\git.exe", ["status"], new Dictionary<string, string>(), null, TimeSpan.FromSeconds(5), TestContext.Current.CancellationToken);

        Assert.Equal((ownRightsCalls, userTokenCalls), (ownRights.Calls.Count, userToken.Calls.Count));
    }

    [Fact]
    public async Task WhenYourOwnRightsCannotBeHadTheProgramIsNotRunElevatedAsync()
    {
        RecordingProcessRunner ownRights = new RecordingProcessRunner(new ProcessResult());
        UserRightsProcessRunner runner = new UserRightsProcessRunner(new FixedElevationService(true), ownRights, new RefusingProcessRunner());

        await Assert.ThrowsAsync<UserRightsUnavailableException>(() => runner.RunAsync(@"C:\Tools\git.exe", ["status"], new Dictionary<string, string>(), null, TimeSpan.FromSeconds(5), TestContext.Current.CancellationToken));

        Assert.Empty(ownRights.Calls);
    }

    [Theory]
    [InlineData("status", "status")]
    [InlineData("core.hooksPath=", "core.hooksPath=")]
    [InlineData(@"C:\plain\", @"C:\plain\")]
    [InlineData("two words", "\"two words\"")]
    [InlineData("", "\"\"")]
    [InlineData("say \"hi\"", "\"say \\\"hi\\\"\"")]
    [InlineData(@"C:\my folder\", "\"C:\\my folder\\\\\"")]
    [InlineData(@"a\""b", "\"a\\\\\\\"b\"")]
    public void EachArgumentIsQuotedTheWayTheCRuntimeSplitsIt(string argument, string expected)
    {
        string line = CommandLine.Build(@"C:\Program Files\Git\cmd\git.exe", [argument]);

        Assert.Equal("\"C:\\Program Files\\Git\\cmd\\git.exe\" " + expected, line);
    }
    #endregion
}
