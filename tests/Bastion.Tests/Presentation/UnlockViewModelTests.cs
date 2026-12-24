using Bastion.Core.Enums;
using Bastion.Core.Models;
using Bastion.Core.Services;
using Bastion.Presentation.Enums;
using Bastion.Presentation.ViewModels;
using Bastion.Tests.Doubles;
using Bastion.Tests.Fixtures;
using Bastion.Windows.Services;
using Bastion.Windows.Unlock;

namespace Bastion.Tests.Presentation;

/// <summary>
/// The Locked files page's states in the design's words: nothing chosen, nothing holding
/// it, held (apps and services apart) and refused with the reason. "Delete at next
/// restart" needs Bastion installed and says so, and "End process" asks first, naming the
/// app, before anything is ended.
/// </summary>
public sealed class UnlockViewModelTests : IDisposable
{
    #region Constants
    private const string Video = @"C:\Users\alex\Videos\Fabrikam launch.mp4";
    private const string HostsFile = @"C:\Windows\System32\drivers\etc\hosts";
    #endregion

    #region Fields
    private readonly TemporaryFolder folder = new TemporaryFolder();
    private readonly FakeUnlockMachine machine = new FakeUnlockMachine();
    private readonly ScriptedDialogService dialogs = new ScriptedDialogService();
    private readonly UnlockLocations locations;
    private readonly FixedAppDataFolder appData;
    private readonly FixedTimeProvider clock;
    private readonly UnlockViewModel unlock;
    #endregion

    public UnlockViewModelTests()
    {
        appData = new FixedAppDataFolder(folder.Root);
        clock = new FixedTimeProvider(new DateTimeOffset(2026, 12, 18, 10, 0, 0, TimeSpan.Zero));
        locations = new UnlockLocations
        {
            WindowsDirectory = @"C:\Windows",
            ProgramFilesFolders = [@"C:\Program Files"],
            ProtectedFolders = [],
            BastionFolders = [@"C:\ProgramData\Bastion Tweaker"],
            BastionProcessId = 4242,
            AntivirusFolders = []
        };
        unlock = CreatePage(UnlockManager.DefaultLookupLimit);
        machine.FinalPaths[Video] = Video;
        machine.FinalPaths[HostsFile] = HostsFile;
    }

    #region Public Methods
    [Fact]
    public async Task AnEmptyPathIsNothingChosenAndAFileNobodyHoldsCanBeDeletedAsync()
    {
        await unlock.InspectAsync("  ");

        Assert.True(unlock.IsNothingChosen);

        await unlock.InspectAsync(Video);

        Assert.Equal(UnlockPageState.NothingHolding, unlock.State);
        Assert.Equal("Delete Fabrikam launch.mp4", unlock.DeleteTitle);
        Assert.True(unlock.CanDelete);
        Assert.False(unlock.CanDeleteAtRestart);
    }

    [Fact]
    public async Task APathInsideTheWindowsFolderIsRefusedWithTheReasonAsync()
    {
        await unlock.InspectAsync(HostsFile);

        Assert.Equal(UnlockPageState.Refused, unlock.State);
        Assert.Equal("Bastion leaves this file alone", unlock.RefusalTitle);
        Assert.StartsWith("It is inside the Windows folder.", unlock.RefusalText, StringComparison.Ordinal);
        Assert.False(unlock.ShowsDeleteCard);
    }

    [Fact]
    public async Task HeldListsAppsAndServicesApartAndDeleteAtRestartNeedsTheInstalledAppAsync()
    {
        machine.Holders.AddRange([new FakeHeldProcess(), new FakeHeldProcess { ProcessId = 2240, Name = "Fabrikam Sync Service", Kind = HolderKind.Service, ServiceName = "FabrikamSync" }]);

        await unlock.InspectAsync(Video);

        Assert.Equal(UnlockPageState.Held, unlock.State);
        Assert.Equal(["Fabrikam Video Editor"], unlock.Apps.Select(row => row.Name));
        Assert.Equal(["Fabrikam Sync Service"], unlock.Services.Select(row => row.Name));
        Assert.Equal((false, false), (unlock.CanDelete, unlock.CanDeleteAtRestart));
        Assert.Contains("needs Bastion installed for all users", unlock.DeleteDetail, StringComparison.Ordinal);

        machine.Installed = true;
        await unlock.InspectAsync(Video);

        Assert.True(unlock.CanDeleteAtRestart);
        Assert.Equal("Close the programs above first, or delete it at the next restart.", unlock.DeleteDetail);
    }

    [Fact]
    public async Task EndProcessAsksAgainstAdviceNamingTheAppBeforeEndingItAsync()
    {
        FakeHeldProcess editor = new FakeHeldProcess();
        machine.Holders.Add(editor);
        await unlock.InspectAsync(Video);
        HolderRowViewModel row = Assert.Single(unlock.Apps);
        dialogs.Answer = false;

        await unlock.EndProcessCommand.ExecuteAsync(row);

        Assert.Equal(["End Fabrikam Video Editor?"], dialogs.AskedAgainstAdvice);
        Assert.Empty(editor.Actions);

        dialogs.Answer = true;
        await unlock.EndProcessCommand.ExecuteAsync(row);

        Assert.Equal(["terminate"], editor.Actions);
    }

    /// <summary>
    /// The bug in 0.3.0: a lookup that never ended left the page checking for ever.
    /// </summary>
    [Fact]
    public async Task ALookupThatNeverEndsSaysBastionCouldNotFinishCheckingAndStillOffersDeleteAsync()
    {
        machine.PendingSearch = new TaskCompletionSource<HolderSearch>();
        using UnlockViewModel page = CreatePage(TimeSpan.FromMilliseconds(300));

        await page.InspectAsync(Video).WaitAsync(TimeSpan.FromSeconds(5), TestContext.Current.CancellationToken);

        Assert.Equal(UnlockPageState.Incomplete, page.State);
        Assert.True(page.ShowsIncomplete);
        Assert.Equal("Finding what holds this file took too long. Choose the file again to retry, or try to delete it.", page.IncompleteText);
        Assert.True(page.ShowsDeleteCard);
        Assert.True(page.CanDelete);
    }

    [Fact]
    public async Task ALookupThatFailsSaysSoInsteadOfCheckingForEverAsync()
    {
        machine.SearchFailure = new IOException("The helper could not start.");

        await unlock.InspectAsync(Video);

        Assert.Equal(UnlockPageState.Incomplete, unlock.State);
        Assert.Equal("Bastion couldn't look for what holds it. Choose it again to retry, or try to delete it.", unlock.IncompleteText);
        Assert.True(unlock.CanDelete);
    }

    [Fact]
    public async Task AnIncompleteSearchThatFoundHoldersShowsThemWithTheWarningAsync()
    {
        machine.SearchStatus = HolderSearchStatus.Incomplete;
        machine.Holders.Add(new FakeHeldProcess());

        await unlock.InspectAsync(Video);

        Assert.Equal(UnlockPageState.Held, unlock.State);
        Assert.True(unlock.ShowsIncomplete);
        Assert.Equal(["Fabrikam Video Editor"], unlock.Apps.Select(row => row.Name));
    }

    [Fact]
    public async Task MoveToRecycleBinAsksNothingAndSaysWhereTheItemWentAsync()
    {
        await unlock.InspectAsync(Video);

        await unlock.MoveToRecycleBinCommand.ExecuteAsync(null);

        Assert.Equal([Video], machine.Recycled);
        Assert.Empty(machine.Deleted);
        Assert.Empty(dialogs.Asked);
        Assert.Equal("Fabrikam launch.mp4 is in your Recycle Bin.", unlock.DoneText);
        Assert.Equal(UnlockPageState.NothingChosen, unlock.State);
    }

    [Theory]
    [InlineData(RecycleResult.NoRights, "You don't have the rights to move Fabrikam launch.mp4 to your Recycle Bin. Select Delete permanently to delete it for good.")]
    [InlineData(RecycleResult.NoRecycleBin, "Fabrikam launch.mp4 can't go to the Recycle Bin on this drive. Select Delete permanently to delete it for good.")]
    public async Task WhenTheRecycleBinCantTakeItNothingIsDeletedAndDeletePermanentlyIsOfferedAsync(RecycleResult result, string message)
    {
        machine.RecycleResult = result;
        await unlock.InspectAsync(Video);

        await unlock.MoveToRecycleBinCommand.ExecuteAsync(null);

        Assert.Empty(machine.Recycled);
        Assert.Empty(machine.Deleted);
        Assert.Equal(message, unlock.MessageText);
        Assert.Equal(UnlockPageState.NothingHolding, unlock.State);
        Assert.True(unlock.CanDelete);
    }

    [Fact]
    public async Task AMoveThatFailsWithoutAReasonSaysSoInAWholeSentenceAsync()
    {
        machine.RecycleResult = RecycleResult.Failed;
        await unlock.InspectAsync(Video);

        await unlock.MoveToRecycleBinCommand.ExecuteAsync(null);

        Assert.Empty(machine.Deleted);
        Assert.Equal("Windows couldn't do this to Fabrikam launch.mp4 and didn't say why.", unlock.MessageText);
    }

    [Fact]
    public async Task DeletePermanentlyAsksFirstAndUsesTheDeleterAsync()
    {
        await unlock.InspectAsync(Video);
        dialogs.Answer = false;

        await unlock.DeletePermanentlyCommand.ExecuteAsync(null);

        Assert.Equal("Delete Fabrikam launch.mp4 permanently?", Assert.Single(dialogs.Asked).Title);
        Assert.Empty(machine.Deleted);

        dialogs.Answer = true;
        await unlock.DeletePermanentlyCommand.ExecuteAsync(null);

        Assert.Equal([Video], machine.Deleted);
        Assert.Equal("Fabrikam launch.mp4 was deleted permanently.", unlock.DoneText);
    }
    #endregion

    #region Private Methods
    private UnlockViewModel CreatePage(TimeSpan lookupLimit)
    {
        FakeServiceHost serviceHost = new FakeServiceHost(new ServiceInfo { Name = "FabrikamSync", DisplayName = "Fabrikam Sync Service", StartType = ServiceStartType.Automatic, State = ServiceState.Running });
        UnlockManager manager = new UnlockManager(machine, machine, new UnlockPolicy(locations), new ServiceManager(serviceHost, serviceHost, new ServiceJournal(appData, TestResets.SetAside()), clock), new PendingDeleteStore(appData, TestResets.SetAside()), new UnlockJournal(appData, TestResets.SetAside()), machine, new FakeAutoScanScheduler(), clock) { LookupLimit = lookupLimit };
        return new UnlockViewModel(manager, new ScriptedFolderPicker(), dialogs, new ResourceFileStrings());
    }
    #endregion

    #region Interface Implementations
    void IDisposable.Dispose()
    {
        unlock.Dispose();
        ((IDisposable)folder).Dispose();
    }
    #endregion
}
