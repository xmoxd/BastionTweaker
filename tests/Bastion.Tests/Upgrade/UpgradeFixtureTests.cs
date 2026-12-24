using System.Text;
using Bastion.Core.Enums;
using Bastion.Core.Interfaces;
using Bastion.Core.Models;
using Bastion.Core.Persistence;
using Bastion.Core.Services;
using Bastion.Tests.Doubles;
using Bastion.Tests.Fixtures;
using Bastion.Vault.Format;
using Bastion.Vault.Model;
using Bastion.Vault.Services;
using Bastion.Windows.Apps;
using Bastion.Windows.AutoScan;
using Bastion.Windows.Cleaning;
using Bastion.Windows.Gaming;
using Bastion.Windows.Health;
using Bastion.Windows.Personal;
using Bastion.Windows.Services;
using Bastion.Windows.Settings;
using Bastion.Windows.Startup;
using Bastion.Windows.Subscriptions;
using Bastion.Windows.Tweaks;
using Bastion.Windows.Unlock;
using Bastion.Windows.UserFiles;

namespace Bastion.Tests.Upgrade;

/// <summary>
/// The data files every earlier release wrote, rebuilt with sample data in Upgrade\Fixtures,
/// load with the current code: nothing is lost, nothing is set aside, and every default a
/// newer version added is filled in. The real-user set is the shapes found on a computer that
/// upgraded, early files of several ages side by side.
/// </summary>
public sealed class UpgradeFixtureTests : IDisposable
{
    #region Constants
    private const string RealUser = "real-user";
    private const string ShownFileName = "reminders-shown.dat";
    private const string FileExtensions = "file-explorer.file-name-extensions";
    #endregion

    #region Static Fields
    private static readonly string[] emptyJournalFolders = ["apps", "services", "startup", "unlock"];
    #endregion

    #region Fields
    private readonly TemporaryFolder folder = new TemporaryFolder();
    private readonly IDataResetLog resets = TestResets.SetAside();
    #endregion

    #region Properties
    public static TheoryData<string> Versions
    {
        get
        {
            return new TheoryData<string>("0.1.0", "0.2.0", "0.3.0", "0.3.1", "0.4.0", "0.5.0", RealUser);
        }
    }
    #endregion

    #region Public Methods
    [Theory]
    [MemberData(nameof(Versions))]
    public void TheDataFolderLoadsWithNothingLost(string version)
    {
        FixedAppDataFolder appData = PlaceData(version);
        int at = Since(version);

        SettingsStore settingsStore = new SettingsStore(appData, resets);
        AppSettings settings = settingsStore.Load();
        Assert.NotNull(settings.BuildFolders);
        Assert.NotNull(settings.Gaming);
        Assert.NotNull(settings.Gaming.AddedGames);
        Assert.NotNull(settings.Gaming.CloseApps);
        Assert.Equal(version == RealUser ? AppTheme.System : AppTheme.Dark, settings.Theme);
        Assert.Equal(at >= 5, settings.Gaming.Mode == GameSessionMode.Automatic);
        Assert.Equal(at < 5, settings.Gaming.UseEfficiencyCores);
        Assert.True(settings.Gaming.HoldBackPrograms);
        Assert.Equal(at >= 2 && version != RealUser, settings.ScanAtSignIn);
        Assert.Equal(at >= 4 && version != RealUser, settings.RemindersAtSignIn);

        IReadOnlyList<string> exclusions = new ExclusionStore(appData, resets, settingsStore).Load();
        Assert.Equal(at >= 1 && version != RealUser ? 1 : 0, exclusions.Count);

        CleanPlanStore plans = new CleanPlanStore(appData, resets);
        CleanPlan plan = plans.LoadLatest()!;
        Assert.Equal(3, plan.Items.Count);
        Assert.NotNull(plan.Exclusions);
        Assert.Equal(plan.Items.Sum(item => item.SizeOnDisk), plan.TotalSizeOnDisk);
        Assert.Equal(@"C:\Users\alex\source\Contoso.App\bin", plan.Items[0].Path);

        IReadOnlyList<CleanRun> runs = new CleanJournal(appData, resets).ReadAll();
        Assert.Equal(version == RealUser ? 2 : 1, runs.Count);
        Assert.All(runs, run => Assert.Equal(CleanOutcome.Completed, run.Outcome));
        Assert.All(runs, run => Assert.NotNull(run.Plan));
        Assert.Equal(at >= 1 ? 2 : 0, runs.Max(run => run.Deleted.Count));

        ComponentStoreMeasurement? measurement = new ComponentStoreMeasurementStore(appData, resets).Load();
        Assert.Equal(at >= 1, measurement != null);

        if (measurement != null)
        {
            Assert.Equal(8, measurement.Finding.Facts.Count);
            Assert.Null(measurement.Finding.LastUsed);
        }

        int journals = at >= 1 && version != RealUser ? 1 : 0;
        Assert.Equal(version == "0.3.1" ? 2 : journals, new StartupJournal(appData, resets).ReadAll().Count);
        Assert.Equal(journals, new ServiceJournal(appData, resets).ReadAll().Count);
        Assert.Equal(journals, new AppJournal(appData, resets).ReadAll().Count);

        IReadOnlyList<AppliedTweak> applied = new TweakStateStore(appData, resets).ReadAll();
        Assert.Equal(at >= 2 ? 1 : 0, applied.Count);
        Assert.All(applied, tweak => Assert.Equal(RegistryValueType.Dword, Assert.Single(tweak.Previous).Type));
        Assert.Equal(at >= 2 ? 1 : 0, new TweakJournal(appData, resets).ReadAll().Count);
        Assert.Equal(at >= 2 && version != RealUser ? 1 : 0, new UnlockJournal(appData, resets).ReadAll().Count);
        Assert.Equal(at >= 2 && version != RealUser ? 1 : 0, new PendingDeleteStore(appData, resets).ReadAll().Count);
        Assert.Equal(at >= 2 && version != RealUser, new AutoScanSummaryStore(appData, resets).Load() != null);

        Assert.Equal(at >= 5 ? 2 : 0, new HealthSnapshotStore(appData, resets).ReadAll().Count);
        IReadOnlyList<ActivityRecord> activity = new ActivityJournal(appData, resets).ReadAll();
        Assert.Equal(at >= 5 ? 1 : 0, activity.Count);
        Assert.All(activity, record => Assert.Equal("Contoso Racing", record.Session!.GameName));

        Assert.Empty(resets.Resets);
    }

    [Theory]
    [MemberData(nameof(Versions))]
    public void ThePersonalFilesLoadWithNothingLost(string version)
    {
        if (Since(version) < 4)
            return;

        string personal = folder.PathOf(@"Local\Bastion\Subscriptions");
        string history = folder.PathOf(@"Local\Bastion\History");
        Protect(version, "subscriptions.json", personal, "subscriptions.dat", "Bastion subscriptions");
        Protect(version, "reminders.json", personal, "reminders.dat", "Bastion reminders");
        Protect(version, "reminders-shown.txt", personal, ShownFileName, "Bastion reminders shown");
        Protect(version, "personal.json", history, "personal.dat", "Bastion personal history");
        ProtectedSubscriptionStore store = new ProtectedSubscriptionStore(new CurrentUserRights(), resets, personal);

        SubscriptionBook book = store.Load(out string? problem)!;
        Assert.Null(problem);
        Subscription subscription = Assert.Single(book.Subscriptions);
        Assert.Equal("Fabrikam Music", subscription.Name);
        Assert.Equal(9.99m, subscription.Amount);
        Assert.Equal(new BillingCycle(CycleUnit.Month, 1), subscription.Cycle);
        Assert.Single(subscription.Payments);
        Assert.Single(subscription.PriceChanges);
        Assert.Equal(0.92m, book.Rates["USD"]);
        Assert.Equal("Fabrikam Music renews in 3 days", Assert.Single(store.LoadReminders()).Title);
        Assert.True(store.LoadShownReminders().SetEquals(["sub-3f2b8c1e-2026-12-21-3", "sub-3f2b8c1e-2026-11-21-3"]));
        Assert.Equal("Fabrikam Music", Assert.Single(new ProtectedPersonalJournal(new CurrentUserRights(), resets, history).ReadAll()).Subject);
        Assert.Empty(resets.Resets);

        // Saving again writes the current format, which reads back the same.
        store.SaveShownReminders(store.LoadShownReminders().ToList());
        Assert.Equal(2, store.LoadShownReminders().Count);
    }

    [Theory]
    [MemberData(nameof(Versions))]
    public void TheVaultStateAndSettingsLoad(string version)
    {
        if (Since(version) < 4)
            return;

        DataReadResult<VaultState> state = DataFileReader.Read(VaultDataFormats.State, Fixture(version, @"vault\state.json"));
        Assert.Equal(DataReadOutcome.Upgraded, state.Outcome);
        Assert.Equal(14UL, state.Value!.HighestGeneration);
        Assert.Equal(1, state.Value.FailedAttempts);

        VaultSettings settings = VaultSettingsCodec.TryParse(Fixture(version, @"vault\settings.json"))!;
        Assert.Equal(10, settings.AutoLockMinutes);
        Assert.False(settings.LockWithWindows);
        Assert.Equal(["reused:contoso"], settings.IgnoredFindings);
    }

    [Fact]
    public void TheGameSessionRecordOf050Loads()
    {
        FixedAppDataFolder appData = PlaceData("0.5.0");
        string record = Path.Join(folder.Root, "game-session", "active.json");
        byte[] plain = File.ReadAllBytes(record);
        File.Delete(record);
        File.WriteAllBytes(Path.Join(folder.Root, "game-session", ActiveSessionStore.FileName), UserDataProtection.Protect(plain, Encoding.UTF8.GetBytes("Bastion game session record v1")));

        ActiveSession session = new ActiveSessionStore(appData, resets).Read()!;

        Assert.Equal("Contoso Racing", session.GameName);
        SessionChange change = Assert.Single(session.Changes);
        Assert.Equal(SessionChangeKind.Priority, change.Kind);
        Assert.Equal(32, change.OriginalPriority);
        Assert.NotNull(change.OriginalCpuSets);
        Assert.Empty(resets.Resets);
    }

    [Fact]
    public void FilesSavedAgainCarryTheFormatVersionAndReadBack()
    {
        FixedAppDataFolder appData = PlaceData("0.3.0");
        TweakStateStore tweaks = new TweakStateStore(appData, resets);
        SettingsStore settings = new SettingsStore(appData, resets);

        settings.Save(settings.Load() with { Theme = AppTheme.Light });
        AppliedTweak old = tweaks.ReadAll()[0];
        tweaks.Save(new AppliedTweak { TweakId = old.TweakId, AppliedAt = new DateTimeOffset(2027, 1, 2, 3, 4, 5, TimeSpan.Zero), Previous = old.Previous });

        string settingsText = File.ReadAllText(Path.Join(folder.Root, "settings", "app.json"));
        string tweaksText = File.ReadAllText(Path.Join(folder.Root, "tweaks", "applied.json"));
        Assert.Contains("\"formatVersion\": 1", settingsText, StringComparison.Ordinal);
        Assert.Contains("\"items\"", tweaksText, StringComparison.Ordinal);
        Assert.Equal(AppTheme.Light, settings.Load().Theme);
        Assert.Equal("1", Assert.Single(Assert.Single(tweaks.ReadAll()).Previous).Text);
        Assert.Empty(resets.Resets);
    }

    [Fact]
    public async Task ATweakAppliedUnderTheOldFormatIsUndoneAfterTheUpgradeAsync()
    {
        using TweakMachine machine = new TweakMachine();
        // Under 0.3.0 the tweak was turned on: Windows shows extensions, and the old bare
        // list keeps the value from before, which Undo must write back.
        machine.Registry.SetValue(RegistryRoot.CurrentUser, TweakMachine.ExplorerAdvanced, "HideFileExt", TweakMachine.Dword(0));
        string changeId = "0306a1b2c3d4e5f60718293a4b5c6d7e";
        machine.Folder.WriteText(@"tweaks\applied.json", "[{\"tweakId\":\"" + FileExtensions + "\",\"appliedAt\":\"2026-12-19T07:11:12.1234567+00:00\",\"previous\":[{\"index\":0,\"missing\":false,\"type\":\"dword\",\"text\":\"1\"}]}]");
        machine.Folder.WriteText(@"journal\tweaks\20261219T0711121234567Z-" + changeId + ".json", "{\"id\":\"" + changeId + "\",\"tweakId\":\"" + FileExtensions + "\",\"turnedOn\":true,\"changedAt\":\"2026-12-19T07:11:12.1234567+00:00\",\"revertsChangeId\":null}");

        IReadOnlyList<TweakStatus> before = await machine.Manager.ReadAllAsync(TestContext.Current.CancellationToken);
        Assert.Equal(TweakState.On, Assert.Single(before, status => status.Definition.Id == FileExtensions).State);

        TweakChangeResult undo = await machine.Manager.UndoAsync(changeId, TestContext.Current.CancellationToken);

        Assert.Equal(TweakChangeResult.Changed, undo);
        Assert.Equal("1", machine.Registry.ReadValue(RegistryRoot.CurrentUser, TweakMachine.ExplorerAdvanced, "HideFileExt")!.Text);
        Assert.Empty(machine.State.ReadAll());
        Assert.Contains(machine.Journal.ReadAll(), change => string.Equals(change.RevertsChangeId, changeId, StringComparison.Ordinal) && !change.TurnedOn);
    }

    [Fact]
    public async Task ATweakTurnedOffUnderTheOldFormatAfterTheUpgradeRestoresTheMissingValueAsync()
    {
        using TweakMachine machine = new TweakMachine();
        machine.Registry.SetValue(RegistryRoot.CurrentUser, TweakMachine.AdvertisingInfo, "Enabled", TweakMachine.Dword(0));
        machine.Folder.WriteText(@"tweaks\applied.json", "[{\"tweakId\":\"privacy.advertising-id\",\"appliedAt\":\"2026-12-19T07:11:12.1234567+00:00\",\"previous\":[{\"index\":0,\"missing\":true,\"type\":\"other\",\"text\":\"\"}]}]");

        TweakChangeResult off = await machine.Manager.TurnOffAsync("privacy.advertising-id", TestContext.Current.CancellationToken);

        Assert.Equal(TweakChangeResult.Changed, off);
        Assert.Null(machine.Registry.ReadValue(RegistryRoot.CurrentUser, TweakMachine.AdvertisingInfo, "Enabled"));
        Assert.Empty(machine.State.ReadAll());
    }
    #endregion

    #region Private Methods
    private FixedAppDataFolder PlaceData(string version)
    {
        Copy(Path.Join(FixtureRoot(version), "data"), folder.Root);

        if (string.Equals(version, RealUser, StringComparison.Ordinal))
        {
            foreach (string name in emptyJournalFolders)
            {
                Directory.CreateDirectory(Path.Join(folder.Root, "journal", name));
            }
        }

        return new FixedAppDataFolder(folder.Root);
    }

    private static void Protect(string version, string fixture, string targetFolder, string fileName, string purpose)
    {
        Directory.CreateDirectory(targetFolder);
        byte[] plain = Fixture(version, Path.Join("personal", fixture));
        File.WriteAllBytes(Path.Join(targetFolder, fileName), UserDataProtection.Protect(plain, Encoding.UTF8.GetBytes(purpose)));
    }
    #endregion

    #region Interface Implementations
    void IDisposable.Dispose()
    {
        ((IDisposable)folder).Dispose();
    }
    #endregion

    #region Static Methods
    private static string FixtureRoot(string version)
    {
        return Path.Join(AppContext.BaseDirectory, "Upgrade", "Fixtures", version);
    }

    private static byte[] Fixture(string version, string relative)
    {
        return File.ReadAllBytes(Path.Join(FixtureRoot(version), relative));
    }

    /// <summary>
    /// How far along the releases a set is, 0 for 0.1.0 to 5 for 0.5.0. The real-user set
    /// holds files up to 0.3.0.
    /// </summary>
    private static int Since(string version)
    {
        return version switch
        {
            "0.1.0" => 0,
            "0.2.0" => 1,
            "0.3.0" => 2,
            "0.3.1" => 3,
            "0.4.0" => 4,
            "0.5.0" => 5,
            _ => 2,
        };
    }

    private static void Copy(string source, string target)
    {
        foreach (string directory in Directory.EnumerateDirectories(source, "*", SearchOption.AllDirectories))
        {
            Directory.CreateDirectory(Path.Join(target, Path.GetRelativePath(source, directory)));
        }

        foreach (string file in Directory.EnumerateFiles(source, "*", SearchOption.AllDirectories))
        {
            File.Copy(file, Path.Join(target, Path.GetRelativePath(source, file)), true);
        }
    }
    #endregion
}
