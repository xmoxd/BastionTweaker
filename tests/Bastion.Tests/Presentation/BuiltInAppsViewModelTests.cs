using System.Globalization;
using Bastion.Core.Enums;
using Bastion.Core.Services;
using Bastion.Presentation.ViewModels;
using Bastion.Tests.Apps;
using Bastion.Tests.Doubles;
using Bastion.Tests.Fixtures;
using Bastion.Windows.Apps;

namespace Bastion.Tests.Presentation;

/// <summary>
/// The Built-in Windows apps tab: the three groups with the suggested apps ticked, the
/// confirmation that says what happens, failures named one by one, Restore, apps that came
/// back after an update, and the never-removed note.
/// </summary>
public sealed class BuiltInAppsViewModelTests : IDisposable
{
    #region Constants
    private const long Megabyte = 1L << 20;
    #endregion

    #region Static Fields
    private static readonly DateTimeOffset now = new DateTimeOffset(2026, 12, 18, 12, 0, 0, TimeSpan.Zero);
    #endregion

    #region Fields
    private readonly TemporaryFolder folder = new TemporaryFolder();
    private readonly CultureInfo originalCulture = CultureInfo.CurrentCulture;
    private readonly ScriptedDialogService dialogs = new ScriptedDialogService();
    private readonly RecordingShellLauncher shell = new RecordingShellLauncher();
    private readonly FakeBuiltInPackages packages;
    private readonly BuiltInAppsViewModel apps;
    #endregion

    public BuiltInAppsViewModelTests()
    {
        CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo("en-US");
        packages = new FakeBuiltInPackages(
            BuiltInAppManagerTests.Package("Clipchamp.Clipchamp", 64 * Megabyte),
            BuiltInAppManagerTests.Package("Microsoft.BingNews", 18 * Megabyte),
            BuiltInAppManagerTests.Package("Microsoft.GamingApp", 210 * Megabyte),
            BuiltInAppManagerTests.Package("Microsoft.Todos", 74 * Megabyte),
            BuiltInAppManagerTests.Package("Microsoft.WindowsStore", 40 * Megabyte));
        AppJournal journal = new AppJournal(new FixedAppDataFolder(folder.Root), TestResets.SetAside());
        BuiltInAppManager manager = new BuiltInAppManager(packages, packages, journal, new FixedTimeProvider(now));
        apps = new BuiltInAppsViewModel(manager, dialogs, shell, new ResourceFileStrings());
    }

    #region Public Methods
    [Fact]
    public async Task AppsAreGroupedWithTheSuggestedOnesTickedAsync()
    {
        await apps.LoadAsync();

        Assert.Equal(["Clipchamp", "Microsoft News"], apps.SuggestedApps.Select(row => row.Name));
        Assert.Equal(["Xbox"], apps.ChoiceApps.Select(row => row.Name));
        Assert.Equal(["To Do"], apps.OtherApps.Select(row => row.Name));
        Assert.Empty(apps.RemovedApps);
        Assert.Equal([true, true, false, false], apps.SuggestedApps.Concat(apps.ChoiceApps).Concat(apps.OtherApps).Select(row => row.IsSelected));
        Assert.Equal(2, apps.SelectedCount);
        Assert.Equal("4 built-in apps · 366 MB", apps.CountText);
        Assert.Equal("2 apps · 82 MB", apps.SuggestedDetailText);
        Assert.Equal(("64 MB · Came with Windows", Recommendation.SuggestedToRemove, "Suggested to remove"), (apps.SuggestedApps[0].DetailText, apps.SuggestedApps[0].Recommendation, apps.SuggestedApps[0].BadgeText));
        Assert.Equal(("Game Pass and Xbox sign-in use it.", Recommendation.YourChoice), (apps.ChoiceApps[0].ReasonText, apps.ChoiceApps[0].Recommendation));
    }

    [Fact]
    public void TheNeverRemovedNoteNamesTheFirstEight()
    {
        Assert.Equal("Never removed: Microsoft Store, Edge, WebView2, Photos, Notepad, Paint, Calculator, Snipping Tool and 17 more. Windows and other apps depend on them.", apps.NeverRemovedText);
    }

    [Fact]
    public async Task RemoveSaysWhatHappensAndCancelChangesNothingAsync()
    {
        await apps.LoadAsync();
        dialogs.Answer = false;

        await apps.SuggestedApps[0].RemoveCommand.ExecuteAsync(null);

        (string title, string message, string detail, string option) = Assert.Single(dialogs.AskedWithOption);
        Assert.Equal("Remove Clipchamp for everyone on this PC?", title);
        Assert.Contains("every user and for new accounts", message, StringComparison.Ordinal);
        Assert.Contains("Files it saved in your folders stay", message, StringComparison.Ordinal);
        Assert.Contains("Removed apps or the Microsoft Store", detail, StringComparison.Ordinal);
        Assert.Contains("big Windows update may also bring it back", detail, StringComparison.Ordinal);
        Assert.Equal("Create a restore point first", option);
        Assert.Empty(packages.Removed);
    }

    [Fact]
    public async Task RemoveSelectedRemovesTheTickedAppsWithoutARestorePointByDefaultAsync()
    {
        await apps.LoadAsync();
        dialogs.Answer = true;

        await apps.RemoveSelectedCommand.ExecuteAsync(null);

        Assert.Equal("Remove 2 apps for everyone on this PC?", Assert.Single(dialogs.AskedWithOption).Title);
        Assert.Equal(["Clipchamp.Clipchamp", "Microsoft.BingNews"], packages.Removed);
        Assert.Empty(packages.RestorePoints);
        Assert.Empty(apps.SuggestedApps);
        Assert.Equal(["Clipchamp", "Microsoft News"], apps.RemovedApps.Select(row => row.Name));
        Assert.Equal("Removed 18 Dec 2026", apps.RemovedApps[0].DetailText);
        Assert.False(apps.IsMessageOpen);
    }

    [Fact]
    public async Task ATickedRestorePointIsMadeFirstAsync()
    {
        await apps.LoadAsync();
        dialogs.Answer = true;
        dialogs.TickOption = true;

        await apps.ChoiceApps[0].RemoveCommand.ExecuteAsync(null);

        Assert.Equal(["Bastion Tweaker: before removing built-in apps"], packages.RestorePoints);
        Assert.Equal(["Microsoft.GamingApp"], packages.Removed);
    }

    [Fact]
    public async Task EveryAppNotRemovedIsNamedWithTheReasonAsync()
    {
        await apps.LoadAsync();
        dialogs.Answer = true;
        packages.Refusals["Clipchamp.Clipchamp"] = "Access is denied.";
        packages.Stubborn.Add("Microsoft.BingNews");

        await apps.RemoveSelectedCommand.ExecuteAsync(null);

        Assert.True(apps.IsMessageOpen);
        Assert.Equal("2 apps were not removed", apps.MessageTitle);
        Assert.Equal("Clipchamp: Access is denied." + Environment.NewLine + "Microsoft News: Windows still has it after removing it.", apps.MessageText);
        Assert.Equal(2, apps.SuggestedApps.Count);
    }

    [Fact]
    public async Task AFailedRestorePointStopsTheRemovalAsync()
    {
        await apps.LoadAsync();
        dialogs.Answer = true;
        dialogs.TickOption = true;
        packages.RestorePointRefusal = "System Protection is off.";

        await apps.RemoveSelectedCommand.ExecuteAsync(null);

        Assert.Empty(packages.Removed);
        Assert.Equal(("No restore point was made, so nothing was removed", "System Protection is off."), (apps.MessageTitle, apps.MessageText));
    }

    [Fact]
    public async Task AppsThatCameBackAreShownAndCanBeRemovedAgainAsync()
    {
        await apps.LoadAsync();
        dialogs.Answer = true;
        await apps.SuggestedApps[0].RemoveCommand.ExecuteAsync(null);
        packages.Add(BuiltInAppManagerTests.Package("Clipchamp.Clipchamp"));

        await apps.LoadAsync();

        Assert.True(apps.HasCameBack);
        Assert.Equal("1 removed app came back", apps.CameBackTitle);
        BuiltInAppRowViewModel clipchamp = apps.SuggestedApps.Single(row => row.Name == "Clipchamp");
        Assert.Equal(("Came back after a Windows update", true), (clipchamp.StateText, clipchamp.IsSelected));

        await apps.RemoveAgainCommand.ExecuteAsync(null);

        Assert.Equal(["Clipchamp.Clipchamp", "Clipchamp.Clipchamp"], packages.Removed);
        Assert.False(apps.HasCameBack);
    }

    [Fact]
    public async Task RestoreRegistersTheAppOrOpensTheStorePageAsync()
    {
        await apps.LoadAsync();
        dialogs.Answer = true;
        await apps.RemoveSelectedCommand.ExecuteAsync(null);
        packages.DeletedFolders.Add(@"C:\Program Files\WindowsApps\Microsoft.BingNews_8wekyb3d8bbwe");

        await apps.RemovedApps.Single(row => row.Name == "Clipchamp").RestoreCommand.ExecuteAsync(null);

        Assert.Equal(["Clipchamp"], apps.SuggestedApps.Select(row => row.Name));
        Assert.Empty(shell.AppLinks);

        await apps.RemovedApps.Single(row => row.Name == "Microsoft News").RestoreCommand.ExecuteAsync(null);

        Assert.Equal(["ms-windows-store://pdp/?ProductId=9WZDNCRFHVFW"], shell.AppLinks);
        Assert.Equal("Windows deleted the files of Microsoft News", apps.MessageTitle);
    }

    [Fact]
    public async Task SearchNarrowsEveryGroupAsync()
    {
        await apps.LoadAsync();

        apps.SearchText = "xbox";

        Assert.Empty(apps.SuggestedApps);
        Assert.Single(apps.ChoiceApps);
        Assert.False(apps.IsListEmpty);

        apps.SearchText = "northwind";

        Assert.True(apps.IsListEmpty);
        Assert.Equal("No built-in apps match your search.", apps.EmptyText);
    }
    #endregion

    #region Interface Implementations
    void IDisposable.Dispose()
    {
        CultureInfo.CurrentCulture = originalCulture;
        ((IDisposable)folder).Dispose();
    }
    #endregion
}
