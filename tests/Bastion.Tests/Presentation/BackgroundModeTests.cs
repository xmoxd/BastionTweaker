using Bastion.Presentation.Enums;
using Bastion.Presentation.Services;
using Bastion.Tests.Doubles;
using Bastion.Tests.Fixtures;
using Bastion.Windows.AutoScan;
using Bastion.Windows.Settings;

namespace Bastion.Tests.Presentation;

/// <summary>
/// Running in the notification area: what closing the window does, the notice shown the
/// first time it hides, the --background start and a second copy's command line, and the
/// sign-in task, which starts only the installed copy and only for one person.
/// </summary>
public sealed class BackgroundModeTests : IDisposable
{
    #region Fields
    private readonly TemporaryFolder folder = new TemporaryFolder();
    private readonly SettingsStore settings;
    #endregion

    public BackgroundModeTests()
    {
        settings = new SettingsStore(new FixedAppDataFolder(folder.CreateFolder("BastionData")), TestResets.SetAside());
    }

    #region Public Methods
    [Fact]
    public void ClosingTheWindowHidesItUntilThePersonQuits()
    {
        BackgroundMode mode = new BackgroundMode(settings, true);

        Assert.Equal(WindowCloseAction.Hide, mode.Decide());
        Assert.True(mode.LocksVaultWhenHidden());

        mode.Quit();

        Assert.Equal(WindowCloseAction.Quit, mode.Decide());
    }

    [Fact]
    public void ClosingQuitsWhenTheSettingIsOffOrInSampleDataMode()
    {
        Assert.Equal(WindowCloseAction.Quit, new BackgroundMode(settings, false).Decide());

        settings.Save(settings.Load() with { KeepRunningInBackground = false });

        Assert.Equal(WindowCloseAction.Quit, new BackgroundMode(settings, true).Decide());
    }

    [Fact]
    public void TheStillRunningNoticeShowsOnlyOnce()
    {
        BackgroundMode mode = new BackgroundMode(settings, true);

        Assert.True(mode.TakeFirstHideNotice());
        Assert.False(mode.TakeFirstHideNotice());
        Assert.False(new BackgroundMode(settings, true).TakeFirstHideNotice());
    }

    [Theory]
    [InlineData(new[] { "--background" }, true)]
    [InlineData(new[] { "--BACKGROUND" }, true)]
    [InlineData(new string[0], false)]
    [InlineData(new[] { "--background", "--sample-data" }, false)]
    [InlineData(new[] { "--link", "--background" }, false)]
    public void OnlyTheBackgroundSwitchAloneStartsHidden(string[] arguments, bool hidden)
    {
        Assert.Equal(hidden, LaunchRequest.Parse(arguments).StartsHidden);
    }

    [Fact]
    public void ASecondCopysCommandLineIsReadWithoutItsProgramPath()
    {
        LaunchRequest link = LaunchRequest.ParseCommandLine("\"C:\\Program Files\\Bastion Tweaker\\BastionTweaker.exe\" --link \"bastion-tweaker:settings\"");
        LaunchRequest background = LaunchRequest.ParseCommandLine("--background");
        LaunchRequest plain = LaunchRequest.ParseCommandLine("\"C:\\Program Files\\Bastion Tweaker\\BastionTweaker.exe\"");
        LaunchRequest broken = LaunchRequest.ParseCommandLine("BastionTweaker.exe --link \"bastion-tweaker:settings\" extra");

        Assert.Equal(AppPage.Settings, link.Page);
        Assert.True(background.StartsHidden);
        Assert.False(plain.IsLink);
        Assert.Null(plain.Page);
        Assert.True(broken.IsLink);
        Assert.Null(broken.Page);
        Assert.Equal(["a b", "c", ""], LaunchRequest.SplitCommandLine("\"a b\"  c \"\""));
    }

    [Fact]
    public void TheSignInTaskStartsTheInstalledCopyInTheBackgroundForOnePerson()
    {
        string xml = SignInStartTaskDefinition.Build("S-1-5-21-1-2-3-1001", @"C:\Program Files\Bastion Tweaker");

        Assert.Contains("<Command>\"C:\\Program Files\\Bastion Tweaker\\BastionTweaker.exe\"</Command>", xml, StringComparison.Ordinal);
        Assert.Contains("<Arguments>--background</Arguments>", xml, StringComparison.Ordinal);
        Assert.Contains("<LogonTrigger><Enabled>true</Enabled><UserId>S-1-5-21-1-2-3-1001</UserId>", xml, StringComparison.Ordinal);
        Assert.Contains("<LogonType>InteractiveToken</LogonType>", xml, StringComparison.Ordinal);
        Assert.Equal(2, xml.Split("<UserId>S-1-5-21-1-2-3-1001</UserId>").Length - 1);
        Assert.Contains("<RunLevel>HighestAvailable</RunLevel>", xml, StringComparison.Ordinal);
        Assert.Contains("<ExecutionTimeLimit>PT0S</ExecutionTimeLimit>", xml, StringComparison.Ordinal);
        Assert.Equal("Open at sign-in (alex)", SignInStartTaskDefinition.TaskName("alex"));
    }
    #endregion

    #region Interface Implementations
    void IDisposable.Dispose()
    {
        ((IDisposable)folder).Dispose();
    }
    #endregion
}
