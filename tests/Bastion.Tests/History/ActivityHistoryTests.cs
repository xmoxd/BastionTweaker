using System.Globalization;
using Bastion.Core.Enums;
using Bastion.Core.Models;
using Bastion.Core.Services;
using Bastion.Presentation.ViewModels;
using Bastion.Tests.Doubles;
using Bastion.Tests.Fixtures;
using Bastion.Windows.Apps;
using Bastion.Windows.Cleaning;
using Bastion.Windows.Health;
using Bastion.Windows.Services;
using Bastion.Windows.Unlock;

namespace Bastion.Tests.History;

/// <summary>
/// Game sessions, repairs, moves and Recycle Bin moves from the activity journal appear in
/// History with their own words and states.
/// </summary>
public sealed class ActivityHistoryTests : IDisposable
{
    #region Fields
    private readonly StartupMachine machine = new StartupMachine("startup-machine");
    private readonly TweakMachine tweaks = new TweakMachine();
    private readonly CultureInfo originalCulture = CultureInfo.CurrentCulture;
    private readonly ActivityJournal activity;
    private readonly HistoryViewModel history;
    #endregion

    public ActivityHistoryTests()
    {
        CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo("en-US");
        FixedAppDataFolder appData = new FixedAppDataFolder(machine.Folder.CreateFolder("History"));
        activity = new ActivityJournal(appData, TestResets.SetAside());
        ServiceJournal serviceJournal = new ServiceJournal(appData, TestResets.SetAside());
        FakeServiceHost host = new FakeServiceHost();
        HistoryReader reader = new HistoryReader(new CleanJournal(appData, TestResets.SetAside()), machine.Journal, serviceJournal, new AppJournal(appData, TestResets.SetAside()), tweaks.Journal, new UnlockJournal(appData, TestResets.SetAside()), null, activity);
        history = new HistoryViewModel(reader, machine.CreateManager(true), new ServiceManager(host, host, serviceJournal, machine.Time), tweaks.Manager, new ResourceFileStrings(), machine.Time);
    }

    #region Public Methods
    [Fact]
    public async Task SessionsRepairsAndMovesAreShownWithTheirStatesAsync()
    {
        DateTimeOffset now = machine.Time.GetUtcNow();
        GameSessionSummary session = new GameSessionSummary { GameName = "Fabrikam Racer", GamePath = @"D:\Games\Racer\racer.exe", StartedAt = now.AddMinutes(-90), EndedAt = now.AddMinutes(-5), HeldBack = ["builder.exe", "sync.exe"] };
        activity.Write(new ActivityRecord { Id = "s", Kind = ActivityKind.GameSession, At = now.AddMinutes(-5), Session = session });
        activity.Write(new ActivityRecord { Id = "r", Kind = ActivityKind.SessionRepaired, At = now.AddMinutes(-4), Session = session, Restored = 3 });
        activity.Write(new ActivityRecord { Id = "m", Kind = ActivityKind.FileMoved, At = now.AddMinutes(-3), Path = @"C:\Users\alex\Videos\Trip", Destination = @"E:\Moved\Trip", Bytes = 10, FileCount = 2 });
        activity.Write(new ActivityRecord { Id = "b", Kind = ActivityKind.MovedToRecycleBin, At = now.AddMinutes(-2), Path = @"C:\Users\alex\Downloads\old.iso" });

        await history.LoadAsync();

        List<HistoryRowViewModel> rows = history.Today.Concat(history.Earlier).ToList();
        Assert.Equal(["Moved old.iso to the Recycle Bin", "Moved Trip to E:\\", "Repaired after an interrupted session", "Game session: Fabrikam Racer"], rows.Select(row => row.Title));
        Assert.Equal(["Large files · C:\\Users\\alex\\Downloads\\old.iso", "Large files · from C:\\Users\\alex\\Videos\\Trip", "Put back 3 changes for Fabrikam Racer", "Lasted 1 h 25 min · held back 2 programs"], rows.Select(row => row.DetailText));
        Assert.Equal(["In the Recycle Bin", "Can't be undone", "Put back", "Put back"], rows.Select(row => row.StateText));
        Assert.Equal([HistoryCategory.LargeFiles, HistoryCategory.LargeFiles, HistoryCategory.GameSession, HistoryCategory.GameSession], rows.Select(row => row.Entry.Category));
        Assert.All(rows, row => Assert.False(row.CanUndo));
    }
    #endregion

    #region Interface Implementations
    void IDisposable.Dispose()
    {
        CultureInfo.CurrentCulture = originalCulture;
        ((IDisposable)machine).Dispose();
        ((IDisposable)tweaks).Dispose();
    }
    #endregion
}
