using Bastion.Core.Enums;
using Bastion.Core.Models;
using Bastion.Presentation.Services;
using Bastion.Presentation.ViewModels;
using Bastion.Tests.Doubles;
using Bastion.Tests.Fixtures;
using Bastion.Windows.Notifications;
using Bastion.Windows.Settings;

namespace Bastion.Tests.Presentation;

/// <summary>
/// Bastion's own notifications against real files in a temporary folder: how each level
/// is shown, cards waiting while Windows is quiet, history kept across starts and trimmed
/// to 50, the card's ten seconds, and history grouped by day.
/// </summary>
public sealed class NotificationCenterTests : IDisposable
{
    #region Fields
    private readonly TemporaryFolder folder = new TemporaryFolder();
    private readonly FixedAppDataFolder appData;
    private readonly SettingsStore settings;
    private readonly FakeNotificationQuietState quiet = new FakeNotificationQuietState();
    private readonly FixedTimeProvider time;
    private readonly RecordingNotificationActions actions = new RecordingNotificationActions();
    private readonly List<string> shown = [];
    #endregion

    public NotificationCenterTests()
    {
        appData = new FixedAppDataFolder(folder.CreateFolder("BastionData"));
        settings = new SettingsStore(appData, TestResets.SetAside());
        DateTime local = new DateTime(2026, 12, 29, 9, 14, 0, DateTimeKind.Unspecified);
        time = new FixedTimeProvider(new DateTimeOffset(local, TimeZoneInfo.Local.GetUtcOffset(local)));
    }

    #region Public Methods
    [Fact]
    public void EachLevelIsShownItsOwnWayAndAllAreKept()
    {
        NotificationCenter center = Create();

        center.Post(Notification("quiet", NotificationLevel.Quiet));
        center.Post(Notification("simple", NotificationLevel.Simple));
        center.Post(Notification("important", NotificationLevel.Important));
        center.Post(Notification("critical", NotificationLevel.Critical));

        Assert.Equal(["toast simple", "card important", "card critical"], shown);
        Assert.Equal(["critical", "important", "simple", "quiet"], center.Records.Select(record => record.Title));
        Assert.Equal(4, center.UnreadCount);
        Assert.All(center.Records, record => Assert.Equal(time.GetLocalNow(), record.CreatedAt));
    }

    [Fact]
    public void WithCardsOffImportantOnesUseWindowsNotifications()
    {
        settings.Save(settings.Load() with { NotificationCards = false });
        NotificationCenter center = Create();

        center.Post(Notification("critical", NotificationLevel.Critical));

        Assert.Equal(["toast critical"], shown);
    }

    [Fact]
    public void CardsWaitWhileWindowsIsQuietAndFullScreenOnlyWhileThatIsOn()
    {
        NotificationCenter center = Create();
        quiet.Quiet = NotificationQuiet.FullScreen;

        center.Post(Notification("during the game", NotificationLevel.Important));
        center.Tick();

        Assert.Empty(shown);
        Assert.Equal(1, center.WaitingCount);

        quiet.Quiet = NotificationQuiet.None;
        center.Tick();

        Assert.Equal(["card during the game"], shown);

        settings.Save(settings.Load() with { QuietDuringFullScreen = false });
        quiet.Quiet = NotificationQuiet.FullScreen;
        center.Post(Notification("full screen allowed", NotificationLevel.Important));
        quiet.Quiet = NotificationQuiet.DoNotDisturb;
        center.Post(Notification("do not disturb", NotificationLevel.Critical));

        Assert.Equal(["card during the game", "card full screen allowed"], shown);
        Assert.Equal(1, center.WaitingCount);
    }

    [Fact]
    public void HistoryIsKeptAcrossStartsTrimmedTo50AndNotAddedTwice()
    {
        NotificationCenter center = Create();

        for (int i = 0; i < NotificationCenter.HistoryLimit + 5; i++)
            center.Post(Notification($"n{i}", NotificationLevel.Quiet) with { CreatedAt = time.GetLocalNow().AddMinutes(i) });

        Assert.NotNull(center.Post(Notification("scan", NotificationLevel.Quiet) with { SourceKey = "scan:1", CreatedAt = time.GetLocalNow().AddHours(2) }));
        Assert.Null(center.Post(Notification("scan again", NotificationLevel.Quiet) with { SourceKey = "scan:1" }));
        center.MarkRead(center.Records[1].Id);

        NotificationCenter reopened = Create();

        Assert.Equal(NotificationCenter.HistoryLimit, reopened.Records.Count);
        Assert.Equal("scan", reopened.Records[0].Title);
        Assert.Equal("n54", reopened.Records[1].Title);
        Assert.True(reopened.Records[1].IsRead);
        Assert.Equal(NotificationCenter.HistoryLimit - 1, reopened.UnreadCount);

        reopened.MarkAllRead();
        Assert.Equal(0, Create().UnreadCount);
        reopened.Clear();
        Assert.Empty(Create().Records);
    }

    [Fact]
    public void AnImportantCardClosesAfterTenSecondsUnlessThePointerIsOnIt()
    {
        NotificationCenter center = Create();
        NotificationRecord record = center.Post(Notification("ready", NotificationLevel.Important))!;
        NotificationCardViewModel card = new NotificationCardViewModel(record, center, actions, new ResourceFileStrings());

        Assert.False(card.Advance(TimeSpan.FromSeconds(6)));
        card.PointerEntered();
        Assert.False(card.Advance(TimeSpan.FromSeconds(30)));
        card.PointerExited();
        Assert.False(card.Advance(TimeSpan.FromSeconds(9)));
        Assert.True(card.Advance(TimeSpan.FromSeconds(1)));
        Assert.True(card.IsClosed);
    }

    [Fact]
    public async Task ACriticalCardStaysUntilAnActionIsChosen()
    {
        NotificationCenter center = Create();
        NotificationRecord record = center.Post(Notification("failed", NotificationLevel.Critical) with { Details = "Expected SHA-256 ec00, got 4a1e.", Actions = [new NotificationAction { Text = "Try again", Command = NotificationCommand.InstallUpdate }, new NotificationAction { Text = "Later", Command = NotificationCommand.Dismiss }] })!;
        NotificationCardViewModel card = new NotificationCardViewModel(record, center, actions, new ResourceFileStrings());

        Assert.False(card.Advance(TimeSpan.FromMinutes(10)));
        Assert.Equal(NotificationGlyphs.Warning, card.Glyph);
        Assert.Equal("Show details", card.DetailsToggleText);
        card.ToggleDetailsCommand.Execute(null);
        Assert.Equal("Hide details", card.DetailsToggleText);
        Assert.True(card.Buttons[0].IsPrimary);
        Assert.False(card.Buttons[1].IsPrimary);

        await card.Buttons[1].RunCommand.ExecuteAsync(null);

        Assert.True(card.IsClosed);
        Assert.Empty(actions.Actions);
        Assert.Equal(0, center.UnreadCount);

        NotificationCardViewModel again = new NotificationCardViewModel(record, center, actions, new ResourceFileStrings());
        await again.Buttons[0].RunCommand.ExecuteAsync(null);

        Assert.Equal([NotificationCommand.InstallUpdate], actions.Actions.Select(action => action.Command));
    }

    [Fact]
    public async Task HistoryIsGroupedByDayAndItsLinkRunsTheAction()
    {
        NotificationCenter center = Create();
        center.Post(Notification("Automatic scans stopped", NotificationLevel.Quiet) with { CreatedAt = time.GetLocalNow().AddDays(-1).AddHours(9), Topic = NotificationTopic.Problem });
        center.Post(Notification("Automatic scan finished", NotificationLevel.Quiet) with { CreatedAt = time.GetLocalNow().AddMinutes(-74), Topic = NotificationTopic.Scan, Actions = [new NotificationAction { Text = "Open Clean", Command = NotificationCommand.OpenPage, Argument = "clean" }] });
        center.Post(Notification("Vault locked", NotificationLevel.Quiet) with { CreatedAt = time.GetLocalNow().AddMinutes(-79), Topic = NotificationTopic.Vault, IsRead = true });
        NotificationHistoryViewModel history = new NotificationHistoryViewModel(center, actions, time, new ResourceFileStrings());

        Assert.Equal(["Today", "Yesterday"], history.Groups.Select(group => group.Header));
        Assert.Equal(["Automatic scan finished", "Vault locked"], history.Groups[0].Rows.Select(row => row.Title));
        Assert.Equal(["08:00", "07:55"], history.Groups[0].Rows.Select(row => row.TimeText));
        Assert.Equal([NotificationGlyphs.Search, NotificationGlyphs.Lock], history.Groups[0].Rows.Select(row => row.Glyph));
        Assert.True(history.Groups[1].Rows[0].IsWarning);
        Assert.Equal("2 new", history.UnreadText);

        await history.Groups[0].Rows[0].RunActionCommand.ExecuteAsync(null);

        Assert.Equal(["clean"], actions.Actions.Select(action => action.Argument));
        Assert.Equal(1, history.UnreadCount);

        history.MarkAllReadCommand.Execute(null);
        Assert.False(history.HasUnread);
        history.ClearAllCommand.Execute(null);
        Assert.True(history.IsEmpty);
    }
    #endregion

    #region Private Methods
    private NotificationCenter Create()
    {
        NotificationCenter center = new NotificationCenter(new NotificationHistoryStore(appData, TestResets.SetAside()), settings, quiet, time);
        center.CardRequested += (sender, record) => shown.Add("card " + record.Title);
        center.ToastRequested += (sender, record) => shown.Add("toast " + record.Title);
        return center;
    }

    private static NotificationRecord Notification(string title, NotificationLevel level)
    {
        return new NotificationRecord { Title = title, Body = "Body of " + title, Level = level, Topic = NotificationTopic.Update };
    }
    #endregion

    #region Interface Implementations
    void IDisposable.Dispose()
    {
        ((IDisposable)folder).Dispose();
    }
    #endregion
}
