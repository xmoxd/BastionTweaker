using Bastion.Core.Enums;
using Bastion.Core.Exceptions;
using Bastion.Core.Models;
using Bastion.Presentation.Services;
using Bastion.Presentation.ViewModels;
using Bastion.Tests.Doubles;
using Bastion.Tests.Fixtures;
using Bastion.Windows.Notifications;
using Bastion.Windows.Settings;

namespace Bastion.Tests.Updates;

/// <summary>
/// The update flow with a fake GitHub: the daily check and its card, a check the person
/// starts, downloading only after Install, the mismatch card, and what Settings says.
/// </summary>
public sealed class UpdateCenterTests : IDisposable
{
    #region Fields
    private readonly TemporaryFolder folder = new TemporaryFolder();
    private readonly FixedAppDataFolder appData;
    private readonly SettingsStore settings;
    private readonly FixedTimeProvider time;
    private readonly FakeUpdates updates = new FakeUpdates();
    private readonly NotificationCenter notifications;
    private readonly ResourceFileStrings strings = new ResourceFileStrings();
    private readonly List<string> cards = [];
    #endregion

    public UpdateCenterTests()
    {
        appData = new FixedAppDataFolder(folder.CreateFolder("BastionData"));
        settings = new SettingsStore(appData, TestResets.SetAside());
        DateTime local = new DateTime(2026, 12, 29, 9, 14, 0, DateTimeKind.Unspecified);
        time = new FixedTimeProvider(new DateTimeOffset(local, TimeZoneInfo.Local.GetUtcOffset(local)));
        notifications = new NotificationCenter(new NotificationHistoryStore(appData, TestResets.SetAside()), settings, new FakeNotificationQuietState(), time);
        notifications.CardRequested += (sender, record) => cards.Add(record.Level + " " + record.Title);
    }

    #region Public Methods
    [Fact]
    public async Task TheDailyCheckPutsANewerReleaseOnACardOnce()
    {
        updates.Release = FakeUpdates.Version("0.7.0");
        UpdateCenter center = Create("0.6.1");

        Assert.True(center.IsCheckDue());
        await center.TickAsync();
        await center.CheckAsync(true, CancellationToken.None);

        Assert.Equal(UpdateState.Available, center.State);
        Assert.Equal(["Important Bastion 0.7.0 is ready to install"], cards);
        NotificationRecord card = notifications.Records[0];
        Assert.Equal("Folders in the vault, backup codes and a tray icon. Bastion restarts to finish, in about a minute.", card.Body);
        Assert.Equal([NotificationCommand.InstallUpdate, NotificationCommand.Dismiss, NotificationCommand.OpenReleasePage], card.Actions.Select(action => action.Command));
        Assert.Empty(updates.Downloaded);
        Assert.False(center.IsCheckDue());
    }

    [Fact]
    public async Task ACheckThePersonStartsShowsTheReleaseInSettingsOnly()
    {
        updates.Release = FakeUpdates.Version("0.7.0");
        UpdateCenter center = Create("0.6.1");

        await center.CheckAsync(false, CancellationToken.None);

        Assert.Equal(UpdateState.Available, center.State);
        Assert.Empty(cards);
    }

    [Fact]
    public async Task TheSameOrAnOlderVersionIsUpToDate()
    {
        updates.Release = FakeUpdates.Version("0.7.0");
        UpdateCenter center = Create("0.7.0.0");

        await center.CheckAsync(true, CancellationToken.None);

        Assert.Equal(UpdateState.UpToDate, center.State);
        Assert.Null(center.Latest);
        Assert.Equal(time.GetUtcNow(), settings.Load().LastUpdateCheck);
        Assert.Empty(cards);
    }

    [Fact]
    public async Task AFailedCheckWaitsAnHourAndTheSwitchTurnsTheDailyCheckOff()
    {
        updates.CheckProblem = new UpdateException(UpdateProblem.Offline, "No connection.");
        UpdateCenter center = Create("0.6.1");

        await center.TickAsync();

        Assert.Equal(UpdateState.CheckFailed, center.State);
        Assert.False(center.IsCheckDue());
        time.Advance(TimeSpan.FromHours(1));
        Assert.True(center.IsCheckDue());

        settings.Save(settings.Load() with { CheckForUpdatesAutomatically = false });
        Assert.False(center.IsCheckDue());
    }

    [Fact]
    public async Task InstallDownloadsChecksAndStartsTheSetupProgram()
    {
        updates.Release = FakeUpdates.Version("0.7.0");
        UpdateCenter center = Create("0.6.1");
        int quits = 0;
        center.InstallStarted += (sender, e) => quits++;

        await center.InstallAsync(CancellationToken.None);

        Assert.Equal(1, updates.Checks);
        Assert.Equal(["BastionTweaker-0.7.0-setup-x64.exe"], updates.Downloaded);
        Assert.Equal([@"C:\ProgramData\Bastion Tweaker\updates\BastionTweaker-0.7.0-setup-x64.exe"], updates.Started);
        Assert.Equal(UpdateState.Installing, center.State);
        Assert.Equal(1, quits);
    }

    [Fact]
    public async Task AFileThatDoesNotMatchPutsUpACardThatStays()
    {
        updates.Release = FakeUpdates.Version("0.7.0");
        updates.DownloadProblem = new UpdateMismatchException("ec00f1c4d8a2b97e0c6f3a51d2e98b47a0c3f6e1d5b2a9c8e7f40312acbf0b", "4a1e9c07b3d8f2a6e5c1b0d94f7a3e2c8b6d5f1a0e9c7b3d2a4f6e8c1aa77d2", "mismatch");
        UpdateCenter center = Create("0.6.1");

        await center.InstallAsync(CancellationToken.None);

        Assert.Equal(UpdateState.DownloadFailed, center.State);
        Assert.Equal(UpdateProblem.Mismatch, center.Problem);
        Assert.Empty(updates.Started);
        Assert.Equal(["Critical The update could not be installed"], cards);
        Assert.Equal("Expected SHA-256 ec00…cbf0b, got 4a1e…a77d2. A network filter or a broken download can cause this. Bastion tries again tomorrow.", notifications.Records[0].Details);
    }

    [Fact]
    public async Task CancellingTheDownloadGoesBackToAvailable()
    {
        updates.Release = FakeUpdates.Version("0.7.0");
        UpdateCenter center = Create("0.6.1");
        await center.CheckAsync(false, CancellationToken.None);
        using CancellationTokenSource cancel = new CancellationTokenSource();
        await cancel.CancelAsync();

        await center.InstallAsync(cancel.Token);

        Assert.Equal(UpdateState.Available, center.State);
        Assert.Empty(updates.Started);
    }

    [Fact]
    public async Task SettingsSaysWhereTheUpdateIs()
    {
        updates.Release = FakeUpdates.Version("0.7.0");
        UpdateCenter center = Create("0.6.1");
        UpdatesViewModel view = new UpdatesViewModel(center, settings, new RecordingShellLauncher(), time, strings);

        Assert.Equal("Bastion 0.6.1", view.Title);
        Assert.True(view.ShowCheck);

        await center.CheckAsync(false, CancellationToken.None);

        Assert.Equal("Bastion 0.7.0 is available", view.Title);
        Assert.StartsWith("You have 0.6.1. Setup program 78 MB, from the GitHub release published ", view.Detail, StringComparison.Ordinal);
        Assert.True(view.ShowInstall);
        Assert.True(view.ShowNotes);
        Assert.Equal(["Folders in the vault.", "Backup codes."], view.Highlights);

        updates.Release = null;
        UpdateCenter later = Create("0.7.0");
        await later.CheckAsync(false, CancellationToken.None);
        UpdatesViewModel upToDate = new UpdatesViewModel(later, settings, new RecordingShellLauncher(), time, strings);

        Assert.Equal("Bastion 0.7.0 is up to date", upToDate.Title);
        Assert.StartsWith("Last checked today at ", upToDate.Detail, StringComparison.Ordinal);
    }
    #endregion

    #region Private Methods
    private UpdateCenter Create(string version)
    {
        return new UpdateCenter(updates, updates, updates, settings, notifications, time, strings, new ImmediateUiDispatcher(), Version.Parse(version));
    }
    #endregion

    #region Interface Implementations
    void IDisposable.Dispose()
    {
        ((IDisposable)folder).Dispose();
    }
    #endregion
}
