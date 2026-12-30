using System.Text.Json;
using Bastion.Agent.Enums;
using Bastion.Agent.Hosting;
using Bastion.Core.Interfaces;
using Bastion.Core.Services;
using Bastion.Tests.Doubles;
using Bastion.Tests.Fixtures;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Hosting;

namespace Bastion.Tests.Agent;

/// <summary>
/// "scan storage" through the agent's real host composition, with the machine-specific
/// sources replaced so every detector reads the temporary machine fixture. The output is
/// checked as JSON, the way the app will read it.
/// </summary>
public sealed class ScanStorageWorkflowTests : IDisposable
{
    #region Fields
    private readonly MachineFixture machine = new MachineFixture();
    #endregion

    #region Public Methods
    [Fact]
    public async Task ScanStoragePrintsTheReportAsJsonWithoutElevationAsync()
    {
        using StringAgentConsole console = new StringAgentConsole();

        AgentExitCode exitCode = await RunAgentAsync(["scan", "storage"], console);

        Assert.Equal(AgentExitCode.Success, exitCode);
        Assert.Contains("Not elevated", console.ErrorText, StringComparison.Ordinal);
        Assert.Contains("[18/18]", console.ErrorText, StringComparison.Ordinal);

        using JsonDocument document = JsonDocument.Parse(console.OutputText);
        JsonElement root = document.RootElement;
        Assert.False(root.GetProperty("isElevated").GetBoolean());

        List<string> categories = root.GetProperty("totals").EnumerateArray().Select(total => total.GetProperty("category").GetString()!).ToList();
        Assert.Equal(["nuGetCache", "buildOutput", "androidEmulator", "developerKit", "temporaryFiles", "componentStore", "systemFile", "virtualMachine", "gameInstall", "protectedFolder", "windowsTemporaryFiles", "otherUsersTemporaryFiles", "windowsUpdateLeftovers", "deliveryOptimizationFiles", "errorReports", "thumbnailCache", "recycleBin", "browserCache"], categories);

        List<JsonElement> findings = root.GetProperty("findings").EnumerateArray().ToList();
        Assert.NotEmpty(findings);
        Assert.All(findings, finding =>
        {
            Assert.False(string.IsNullOrEmpty(finding.GetProperty("path").GetString()));
            Assert.True(finding.GetProperty("sizeOnDisk").GetInt64() >= 0);
            Assert.False(string.IsNullOrEmpty(finding.GetProperty("explanationKey").GetString()));
        });
    }

    [Fact]
    public async Task ScanStorageNeverPrintsADeleteActionForAProtectedFolderAsync()
    {
        using StringAgentConsole console = new StringAgentConsole();
        ProtectedStoragePolicy policy = new ProtectedStoragePolicy(machine.Locations);

        AgentExitCode exitCode = await RunAgentAsync(["scan", "storage"], console);

        Assert.Equal(AgentExitCode.Success, exitCode);
        using JsonDocument document = JsonDocument.Parse(console.OutputText);
        List<JsonElement> findings = document.RootElement.GetProperty("findings").EnumerateArray().ToList();
        List<JsonElement> touchingProtected = findings.Where(finding => policy.FindOverlap(finding.GetProperty("path").GetString()!) != null).ToList();

        Assert.Equal(4, touchingProtected.Count);
        Assert.All(touchingProtected, finding => Assert.NotEqual("delete", finding.GetProperty("action").GetString()));
        Assert.All(touchingProtected, finding => Assert.NotEqual("move", finding.GetProperty("action").GetString()));

        List<JsonElement> protectedFolders = findings.Where(finding => finding.GetProperty("category").GetString() == "protectedFolder").ToList();
        Assert.Equal(3, protectedFolders.Count);
        Assert.All(protectedFolders, finding =>
        {
            Assert.Equal("protected", finding.GetProperty("safety").GetString());
            Assert.Equal("none", finding.GetProperty("action").GetString());
        });
    }

    [Fact]
    public async Task BuildRootsOnTheCommandLineReplaceTheDefaultsAsync()
    {
        using StringAgentConsole console = new StringAgentConsole();
        string libraryRoot = Path.Join(machine.ProfilePath, @"source\Lib");

        AgentExitCode exitCode = await RunAgentAsync(["scan", "storage", "--build-root", libraryRoot], console);

        Assert.Equal(AgentExitCode.Success, exitCode);
        using JsonDocument document = JsonDocument.Parse(console.OutputText);
        List<string> buildOutput = document.RootElement.GetProperty("findings").EnumerateArray()
            .Where(finding => finding.GetProperty("category").GetString() == "buildOutput")
            .Select(finding => finding.GetProperty("path").GetString()!)
            .ToList();
        Assert.Equal([Path.Join(libraryRoot, "obj")], buildOutput);
    }

    [Theory]
    [InlineData("scan")]
    [InlineData("scan disks")]
    [InlineData("scan storage --build-root")]
    [InlineData("scan storage --unknown")]
    public async Task AMalformedScanCommandIsAUsageErrorAndPrintsNothingAsync(string commandLine)
    {
        using StringAgentConsole console = new StringAgentConsole();

        AgentExitCode exitCode = await RunAgentAsync(commandLine.Split(' '), console);

        Assert.Equal(AgentExitCode.UsageError, exitCode);
        Assert.Empty(console.OutputText);
        Assert.NotEmpty(console.ErrorText);
    }
    #endregion

    #region Private Methods
    private async Task<AgentExitCode> RunAgentAsync(string[] arguments, StringAgentConsole console)
    {
        HostApplicationBuilder builder = AgentHostBuilder.Create(arguments);
        builder.Services.Replace(ServiceDescriptor.Singleton<Bastion.Agent.Interfaces.IAgentConsole>(console));
        builder.Services.Replace(ServiceDescriptor.Singleton<IElevationService>(new FixedElevationService(false)));
        machine.ReplaceAgentServices(builder.Services, machine.Locations);

        using IHost host = builder.Build();
        AgentApplication application = host.Services.GetRequiredService<AgentApplication>();
        return await application.RunAsync(arguments, TestContext.Current.CancellationToken);
    }
    #endregion

    #region Interface Implementations
    void IDisposable.Dispose()
    {
        ((IDisposable)machine).Dispose();
    }
    #endregion
}
