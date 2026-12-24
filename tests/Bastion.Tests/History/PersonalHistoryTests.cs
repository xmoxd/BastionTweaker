using System.Globalization;
using System.Text;
using Bastion.Core.Enums;
using Bastion.Core.Models;
using Bastion.Core.Services;
using Bastion.Presentation.ViewModels;
using Bastion.Tests.Doubles;
using Bastion.Tests.Fixtures;
using Bastion.Windows.Apps;
using Bastion.Windows.Cleaning;
using Bastion.Windows.Personal;
using Bastion.Windows.Services;
using Bastion.Windows.Unlock;
using Bastion.Windows.UserFiles;

namespace Bastion.Tests.History;

/// <summary>
/// Vault and subscription actions reach History by title only, from a list kept in the
/// person's own profile and protected for them, read back as untrusted input.
/// </summary>
public sealed class PersonalHistoryTests : IDisposable
{
    #region Static Fields
    private static readonly DateTimeOffset now = new DateTimeOffset(2026, 12, 18, 12, 0, 0, TimeSpan.Zero);
    #endregion

    #region Fields
    private readonly TemporaryFolder folder = new TemporaryFolder();
    private readonly ProtectedPersonalJournal journal;
    #endregion

    public PersonalHistoryTests()
    {
        journal = new ProtectedPersonalJournal(new CurrentUserRights(), TestResets.SetAside(), folder.PathOf(@"Local\Bastion\History"));
    }

    #region Public Methods
    [Fact]
    public void ActionsAreKeptInOrderAndTheFileIsProtected()
    {
        journal.Write(Change("a", PersonalArea.Vault, PersonalAction.Created, "GitHub", now.AddMinutes(-2)));
        journal.Write(Change("b", PersonalArea.Vault, PersonalAction.Copied, "GitHub", now.AddMinutes(-1)));
        journal.Write(Change("c", PersonalArea.Subscription, PersonalAction.MarkedPaid, "Contoso Stream", now));

        IReadOnlyList<PersonalChange> changes = journal.ReadAll();

        Assert.Equal(["a", "b", "c"], changes.Select(change => change.Id));
        Assert.Equal([PersonalAction.Created, PersonalAction.Copied, PersonalAction.MarkedPaid], changes.Select(change => change.Action));
        byte[] onDisk = File.ReadAllBytes(Path.Join(journal.Folder, "personal.dat"));
        Assert.DoesNotContain("GitHub", Encoding.UTF8.GetString(onDisk), StringComparison.Ordinal);
        Assert.DoesNotContain("Contoso", Encoding.Unicode.GetString(onDisk), StringComparison.Ordinal);
    }

    [Fact]
    public void NothingIsCreatedUntilSomethingIsRecorded()
    {
        Assert.Empty(journal.ReadAll());
        Assert.False(Directory.Exists(journal.Folder));
    }

    [Fact]
    public void SubjectsLoseControlCharactersAndAreShortened()
    {
        journal.Write(Change("a", PersonalArea.Vault, PersonalAction.Created, "Line one\r\nLine two\u0007", now));
        journal.Write(Change("b", PersonalArea.Vault, PersonalAction.Created, new string('x', 500), now));

        IReadOnlyList<PersonalChange> changes = journal.ReadAll();

        Assert.Equal("Line oneLine two", changes[0].Subject);
        Assert.Equal(PersonalJournalCodec.MaximumSubjectLength, changes[1].Subject.Length);
    }

    [Fact]
    public void AChangedOrForeignFileReadsAsEmpty()
    {
        journal.Write(Change("a", PersonalArea.Vault, PersonalAction.Created, "GitHub", now));
        string path = Path.Join(journal.Folder, "personal.dat");
        byte[] bytes = File.ReadAllBytes(path);
        bytes[^5] ^= 0x40;
        File.WriteAllBytes(path, bytes);

        Assert.Empty(journal.ReadAll());
    }

    [Theory]
    [InlineData("""[{"Id":"a","Area":"Vault","Action":"Created"}]""")]
    [InlineData("""[{"Id":"a","Area":"Vault","Action":"Launched","Subject":"x"}]""")]
    [InlineData("""[{"Id":"a","Area":"Nowhere","Action":"Created","Subject":"x"}]""")]
    [InlineData("""{"not":"a list"}""")]
    [InlineData("""[null]""")]
    public void UnreadableEntriesAreLeftOut(string json)
    {
        Assert.Empty(PersonalJournalCodec.Parse(Encoding.UTF8.GetBytes(json)));
    }

    [Fact]
    public void OnlyTheNewestEntriesAreKeptAndHugeFilesAreRefused()
    {
        List<PersonalChange> many = [.. Enumerable.Range(0, PersonalJournalCodec.MaximumEntries + 50).Select(index => Change(index.ToString(CultureInfo.InvariantCulture), PersonalArea.Vault, PersonalAction.Changed, "Item", now))];

        List<PersonalChange> kept = PersonalJournalCodec.Parse(PersonalJournalCodec.Serialize(many));

        Assert.Equal(PersonalJournalCodec.MaximumEntries, kept.Count);
        Assert.Equal("50", kept[0].Id);
        Assert.Empty(PersonalJournalCodec.Parse(new byte[PersonalJournalCodec.MaximumBytes + 1]));
    }

    [Fact]
    public async Task HistoryShowsVaultAndSubscriptionActionsByTitleAsync()
    {
        CultureInfo original = CultureInfo.CurrentCulture;
        CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo("en-US");

        try
        {
            FixedAppDataFolder appData = new FixedAppDataFolder(folder.CreateFolder("Data"));
            StartupMachine machine = new StartupMachine("startup-machine");
            TweakMachine tweaks = new TweakMachine();
            FakeServiceHost host = new FakeServiceHost();
            ServiceJournal serviceJournal = new ServiceJournal(appData, TestResets.SetAside());
            HistoryReader reader = new HistoryReader(new CleanJournal(appData, TestResets.SetAside()), machine.Journal, serviceJournal, new AppJournal(appData, TestResets.SetAside()), tweaks.Journal, new UnlockJournal(appData, TestResets.SetAside()), journal);
            journal.Write(Change("a", PersonalArea.Vault, PersonalAction.Copied, "GitHub", machine.Time.GetUtcNow().AddMinutes(-2)));
            journal.Write(Change("b", PersonalArea.Subscription, PersonalAction.Skipped, "Contoso Stream", machine.Time.GetUtcNow().AddMinutes(-1)));
            HistoryViewModel history = new HistoryViewModel(reader, machine.CreateManager(true), new ServiceManager(host, host, serviceJournal, machine.Time), tweaks.Manager, new ResourceFileStrings(), machine.Time);

            await history.LoadAsync();

            Assert.Equal(["Skipped a charge for Contoso Stream", "Copied a value from GitHub"], history.Today.Select(row => row.Title));
            Assert.Equal(["Subscriptions", "Vault"], history.Today.Select(row => row.DetailText));
            Assert.All(history.Today, row => Assert.Equal((false, string.Empty), (row.CanUndo, row.StateText)));
            Assert.Equal([HistoryState.Recorded, HistoryState.Recorded], reader.ReadAll().Select(entry => entry.State));
            ((IDisposable)machine).Dispose();
        }
        finally
        {
            CultureInfo.CurrentCulture = original;
        }
    }
    #endregion

    #region Interface Implementations
    void IDisposable.Dispose()
    {
        ((IDisposable)folder).Dispose();
    }
    #endregion

    #region Static Methods
    private static PersonalChange Change(string id, PersonalArea area, PersonalAction action, string subject, DateTimeOffset at)
    {
        return new PersonalChange { Id = id, Area = area, Action = action, Subject = subject, At = at };
    }
    #endregion
}
