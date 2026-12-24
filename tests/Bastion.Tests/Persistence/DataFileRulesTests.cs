using System.Text;
using Bastion.Core.Enums;
using Bastion.Core.Interfaces;
using Bastion.Core.Models;
using Bastion.Core.Persistence;
using Bastion.Core.Services;
using Bastion.Tests.Doubles;
using Bastion.Tests.Fixtures;
using Bastion.Tests.Vault;
using Bastion.Vault.Enums;
using Bastion.Vault.Model;
using Bastion.Vault.Services;
using Bastion.Windows.Cleaning;
using Bastion.Windows.Serialization;
using Bastion.Windows.Settings;
using Bastion.Windows.Tweaks;

namespace Bastion.Tests.Persistence;

/// <summary>
/// The rules every data file follows: a file from any earlier version loads, missing parts
/// get their defaults, unknown parts are ignored, and a file that cannot be read never stops
/// the app. The app sets it aside under a clear name, starts with defaults for that part only
/// and reports it; the background program and the agent never move a file; the vault's own
/// files are never set aside or written over.
/// </summary>
public sealed class DataFileRulesTests : IDisposable
{
    #region Fields
    private readonly TemporaryFolder folder = new TemporaryFolder();
    private readonly IDataResetLog resets = TestResets.SetAside();
    #endregion

    #region Public Methods
    [Theory]
    [InlineData("{}")]
    [InlineData("{\"gaming\": null, \"buildFolders\": null}")]
    [InlineData("{\"gaming\": {}, \"theme\": \"light\", \"somethingNewer\": [1, 2, 3]}")]
    [InlineData("{\"formatVersion\": 1, \"gaming\": {\"addedGames\": [null, \"D:\\\\Games\\\\contoso.exe\"]}}")]
    public void SettingsWithMissingNullOrUnknownPartsLoadWithDefaults(string json)
    {
        DataReadResult<AppSettings> result = DataFileReader.Read(WindowsDataFormats.Settings, Encoding.UTF8.GetBytes(json));

        Assert.True(result.IsUsable, result.Problem);
        AppSettings settings = result.Value!;
        Assert.NotNull(settings.BuildFolders);
        Assert.NotNull(settings.Gaming);
        Assert.True(settings.Gaming.HoldBackPrograms);
        Assert.True(settings.Gaming.PauseScans);
        Assert.Equal(GameSessionSettings.DefaultRestoreAfterSeconds, settings.Gaming.RestoreAfterSeconds);
        Assert.DoesNotContain(null, settings.Gaming.AddedGames);
    }

    [Fact]
    public void AFileWithoutAVersionIsReadAsTheOldestFormatAndUpgraded()
    {
        DataReadResult<List<AppliedTweak>> result = DataFileReader.Read(WindowsDataFormats.TweakState, "[{\"tweakId\":\"privacy.advertising-id\"}]"u8);

        Assert.Equal(DataReadOutcome.Upgraded, result.Outcome);
        Assert.Equal(0, result.FileVersion);
        Assert.NotNull(Assert.Single(result.Value!).Previous);
    }

    [Fact]
    public void ListsAreWrittenInAVersionedEnvelopeAndReadBack()
    {
        List<string> paths = [@"C:\Users\alex\source\Fabrikam.Keep"];

        byte[] written = DataFileReader.Write(WindowsDataFormats.Exclusions, paths);
        DataReadResult<List<string>> result = DataFileReader.Read(WindowsDataFormats.Exclusions, written);

        Assert.StartsWith("{", Encoding.UTF8.GetString(written).TrimStart(), StringComparison.Ordinal);
        Assert.Contains("\"formatVersion\": 1", Encoding.UTF8.GetString(written), StringComparison.Ordinal);
        Assert.Equal(DataReadOutcome.Loaded, result.Outcome);
        Assert.Equal(paths, result.Value);
    }

    [Fact]
    public void AFileFromANewerVersionIsNotGuessedAt()
    {
        DataReadResult<AppSettings> result = DataFileReader.Read(WindowsDataFormats.Settings, "{\"formatVersion\": 99, \"theme\": \"dark\"}"u8);

        Assert.Equal(DataReadOutcome.NewerVersion, result.Outcome);
        Assert.Null(result.Value);
        Assert.Contains("newer", result.Problem, StringComparison.OrdinalIgnoreCase);
    }

    [Theory]
    [InlineData("")]
    [InlineData("not json")]
    [InlineData("{\"theme\": 7}")]
    [InlineData("{\"theme\": \"purple\"}")]
    [InlineData("[1, 2, 3]")]
    [InlineData("{\"buildFolders\": \"C:\\\\\"}")]
    public void AFileThatCannotBeReadIsReportedNotThrown(string json)
    {
        DataReadResult<AppSettings> result = DataFileReader.Read(WindowsDataFormats.Settings, Encoding.UTF8.GetBytes(json));

        Assert.Equal(DataReadOutcome.Unreadable, result.Outcome);
        Assert.Null(result.Value);
        Assert.False(string.IsNullOrEmpty(result.Problem));
    }

    [Fact]
    public void ARecordMissingARequiredPartIsUnreadable()
    {
        DataReadResult<CleanPlan> result = DataFileReader.Read(WindowsDataFormats.CleanPlan, "{\"createdAt\": \"2026-12-12T10:05:12+00:00\"}"u8);

        Assert.Equal(DataReadOutcome.Unreadable, result.Outcome);
    }

    [Fact]
    public void DeepNestingIsRefused()
    {
        string json = new string('[', 200) + new string(']', 200);

        Assert.Equal(DataReadOutcome.Unreadable, DataFileReader.Read(WindowsDataFormats.Exclusions, Encoding.UTF8.GetBytes(json)).Outcome);
    }

    [Fact]
    public void UnreadableSettingsAreSetAsideAndTheAppStartsWithDefaults()
    {
        folder.WriteText(@"settings\app.json", "{ this is not json");
        SettingsStore store = new SettingsStore(new FixedAppDataFolder(folder.Root), resets);

        AppSettings settings = store.Load();

        Assert.Equal(AppTheme.System, settings.Theme);
        DataReset reset = Assert.Single(resets.Resets);
        Assert.Equal(DataKind.Settings, reset.Kind);
        Assert.False(File.Exists(folder.PathOf(@"settings\app.json")));
        Assert.StartsWith(folder.PathOf(@"settings\app.json") + ".unreadable-", reset.SetAsidePath, StringComparison.OrdinalIgnoreCase);
        Assert.Equal("{ this is not json", File.ReadAllText(reset.SetAsidePath!));

        // Only that part was reset: saving and loading again work as usual.
        store.Save(settings with { Theme = AppTheme.Dark });
        Assert.Equal(AppTheme.Dark, store.Load().Theme);
        Assert.Single(resets.Resets);
    }

    [Fact]
    public void ASettingsFileFromANewerVersionIsSetAsideTooAndNotOverwritten()
    {
        folder.WriteText(@"settings\app.json", "{\"formatVersion\": 99}");
        SettingsStore store = new SettingsStore(new FixedAppDataFolder(folder.Root), resets);

        store.Load();

        DataReset reset = Assert.Single(resets.Resets);
        Assert.Equal("{\"formatVersion\": 99}", File.ReadAllText(reset.SetAsidePath!));
    }

    [Fact]
    public void TheBackgroundProgramNeverMovesAFile()
    {
        folder.WriteText(@"settings\app.json", "{ this is not json");
        DataResetLog background = new DataResetLog(false);
        SettingsStore store = new SettingsStore(new FixedAppDataFolder(folder.Root), background);

        // Refused, so nothing in the background program writes over it.
        Assert.Throws<InvalidDataException>(() => store.Load());
        Assert.Equal("{ this is not json", File.ReadAllText(folder.PathOf(@"settings\app.json")));
        Assert.Empty(background.Resets);
    }

    [Fact]
    public void ASetAsideNameIsNeverReused()
    {
        string path = folder.PathOf(@"settings\app.json");
        DateTimeOffset at = new DateTimeOffset(2026, 12, 23, 8, 0, 0, TimeSpan.Zero);
        string first = DataFiles.SetAsidePath(path, at);
        folder.WriteText(@"settings\" + Path.GetFileName(first), "old");

        string second = DataFiles.SetAsidePath(path, at);

        Assert.Equal(path + ".unreadable-20261223T080000Z", first);
        Assert.Equal(first + "-2", second);
    }

    [Fact]
    public void AnUnreadableRecordInAJournalIsSetAsideAndTheOthersStillLoad()
    {
        TweakJournal journal = new TweakJournal(new FixedAppDataFolder(folder.Root), resets);
        journal.Write(new TweakChange { Id = "a1", TweakId = "privacy.advertising-id", TurnedOn = true, ChangedAt = new DateTimeOffset(2026, 12, 19, 7, 0, 0, TimeSpan.Zero) });
        folder.WriteText(@"journal\tweaks\20261219T0800000000000Z-broken.json", "{\"id\":");

        TweakChange change = Assert.Single(journal.ReadAll());

        Assert.Equal("a1", change.Id);
        Assert.Equal(DataKind.TweakHistory, Assert.Single(resets.Resets).Kind);
    }

    [Fact]
    public void AnExclusionListThatHadToBeResetTurnsAutomaticCleaningOff()
    {
        FixedAppDataFolder appData = new FixedAppDataFolder(folder.Root);
        SettingsStore settings = new SettingsStore(appData, resets);
        settings.Save(new AppSettings { CleanSafeItemsAutomatically = true });
        folder.WriteText(@"settings\exclusions.json", "[\"C:\\\\Users\\\\alex\\\\source\\\\Fabrikam.Keep\"");

        IReadOnlyList<string> exclusions = new ExclusionStore(appData, resets, settings).Load();

        Assert.Empty(exclusions);
        Assert.False(settings.Load().CleanSafeItemsAutomatically);
        Assert.Equal(DataKind.Exclusions, Assert.Single(resets.Resets).Kind);
    }

    [Fact]
    public void ShownRemindersInTheOldPlainListAreRead()
    {
        DataReadResult<List<string>> result = DataFileReader.Read(PersonalDataFormats.ShownReminders, "sub-1-2027-01-21-3\r\n2027\r\n"u8);

        Assert.True(result.IsUsable, result.Problem);
        Assert.Equal(["sub-1-2027-01-21-3", "2027"], result.Value);
    }

    [Fact]
    public void AnUnreadableVaultStateIsNeverWrittenOver()
    {
        using VaultFixture vault = new VaultFixture();
        vault.Create();
        vault.Store.Lock();
        byte[] damaged = Encoding.UTF8.GetBytes("{\"vaultId\": ");
        vault.Storage.State = damaged;

        VaultUnlockResult wrong = vault.Store.Unlock("not the password at all");
        vault.Time.Advance(wrong.Wait);
        VaultUnlockResult right = vault.Store.Unlock(VaultFixture.Password);

        Assert.Equal(VaultUnlockOutcome.WrongPassword, wrong.Outcome);
        Assert.Equal(VaultUnlockOutcome.Unlocked, right.Outcome);
        Assert.True(vault.Store.StateUnreadable);
        Assert.Equal(damaged, vault.Storage.State);
    }

    [Fact]
    public void UnreadableVaultSettingsAreNeverReplaced()
    {
        Assert.Null(VaultSettingsCodec.TryParse("{\"autoLockMinutes\": \"soon\"}"u8.ToArray()));
        VaultSettings defaults = VaultSettingsCodec.Parse("{\"autoLockMinutes\": \"soon\"}"u8.ToArray());
        Assert.True(defaults.LockWithWindows);
    }
    #endregion

    #region Interface Implementations
    void IDisposable.Dispose()
    {
        ((IDisposable)folder).Dispose();
    }
    #endregion
}
