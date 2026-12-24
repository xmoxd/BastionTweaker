using System.Reflection.PortableExecutable;
using Bastion.Background;
using Bastion.Background.Enums;
using Bastion.Core.Enums;
using Bastion.Core.Models;
using Bastion.Core.Services;
using Microsoft.Extensions.DependencyInjection;

namespace Bastion.Tests.Background;

/// <summary>
/// Bastion.Background: a Windows program with no console, three fixed command words and
/// nothing else, and nothing run outside the installed folder.
/// </summary>
public sealed class BackgroundWorkflowTests
{
    #region Constants
    private const ushort WindowsGuiSubsystem = 2;
    #endregion

    #region Public Methods
    [Theory]
    [InlineData("sign-in", BackgroundCommand.SignIn)]
    [InlineData("weekly", BackgroundCommand.Weekly)]
    [InlineData("notify", BackgroundCommand.Notify)]
    [InlineData("game-watch", BackgroundCommand.GameWatch)]
    public void EachOfTheFourCommandWordsIsAccepted(string word, BackgroundCommand expected)
    {
        Assert.Equal(expected, BackgroundCommandLine.Parse([word]));
        Assert.Equal(word, BackgroundCommandLine.Format(expected));
    }

    [Theory]
    [InlineData()]
    [InlineData("")]
    [InlineData("Sign-In")]
    [InlineData("auto-scan")]
    [InlineData("notify", "now")]
    [InlineData("sign-in", @"C:\Users\Public\evil.json")]
    [InlineData(@"C:\Users\Public\evil.json")]
    [InlineData("--list", "notify")]
    [InlineData(" notify")]
    public void AnythingElseOnTheCommandLineIsRefused(params string[] arguments)
    {
        Assert.Null(BackgroundCommandLine.Parse(arguments));
    }

    [Fact]
    public void ItsServicesAllResolve()
    {
        using ServiceProvider services = BackgroundServices.Create().BuildServiceProvider(new ServiceProviderOptions { ValidateOnBuild = true, ValidateScopes = true });

        Assert.NotNull(services.GetRequiredService<BackgroundApplication>());
    }

    [Fact]
    public async Task OutsideTheInstalledFolderNothingRunsAsync()
    {
        using ServiceProvider services = BackgroundServices.Create().BuildServiceProvider();
        BackgroundApplication application = services.GetRequiredService<BackgroundApplication>();

        foreach (BackgroundCommand command in Enum.GetValues<BackgroundCommand>())
            Assert.Equal(BackgroundExitCode.NotInstalled, await application.RunAsync(command, TestContext.Current.CancellationToken));
    }

    [Fact]
    public void TheProgramIsBuiltForTheWindowsSubsystemSoWindowsNeverGivesItAConsole()
    {
        string program = Path.Join(AppContext.BaseDirectory, "Bastion.Background.exe");
        Assert.True(File.Exists(program), program);

        using FileStream stream = File.OpenRead(program);
        using PEReader reader = new PEReader(stream);

        Assert.Equal(WindowsGuiSubsystem, (ushort)reader.PEHeaders.PEHeader!.Subsystem);
    }

    [Fact]
    public void OnlyAScanThatHasJustFinishedIsShown()
    {
        DateTimeOffset now = new DateTimeOffset(2026, 12, 20, 9, 0, 0, TimeSpan.Zero);

        Assert.True(BackgroundApplication.IsFresh(new AutoScanSummary { FinishedAt = now.AddMinutes(-2) }, now));
        Assert.False(BackgroundApplication.IsFresh(new AutoScanSummary { FinishedAt = now.AddHours(-3) }, now));
        Assert.False(BackgroundApplication.IsFresh(new AutoScanSummary { FinishedAt = now.AddMinutes(5) }, now));
    }
    #endregion
}
