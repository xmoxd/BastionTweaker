using Bastion.Core.Interfaces;
using Bastion.Tests.Doubles;
using System.Text;
using Bastion.Core.Models;
using Bastion.Core.Services;
using Bastion.Tests.Fixtures;
using Bastion.Windows.Subscriptions;
using Bastion.Windows.UserFiles;

namespace Bastion.Tests.Windows;

/// <summary>
/// The subscriptions files on disk: protected for this Windows user, never readable as
/// plain text, refused when changed, and CSV written and read without following links.
/// </summary>
public sealed class SubscriptionFilesOnDiskTests : IDisposable
{
    #region Fields
    private readonly TemporaryFolder folder = new TemporaryFolder();
    private readonly IDataResetLog resets = TestResets.SetAside();
    private readonly ProtectedSubscriptionStore store;
    #endregion

    public SubscriptionFilesOnDiskTests()
    {
        store = new ProtectedSubscriptionStore(new CurrentUserRights(), resets, folder.PathOf(@"Local\Bastion\Subscriptions"));
    }

    #region Public Methods
    [Fact]
    public void SubscriptionsAreProtectedOnDiskAndReadBack()
    {
        Assert.Empty(store.Load(out string? none)!.Subscriptions);
        Assert.Null(none);
        Assert.False(Directory.Exists(store.Folder), "Looking for subscriptions created a folder.");

        SubscriptionBook book = new SubscriptionBook { Subscriptions = [new Subscription { Name = "Fabrikam Music", Amount = 9.99m, Currency = "EUR", NextDue = new DateOnly(2027, 2, 1), PaymentMethod = "Visa ending 4242" }] };
        store.Save(book);

        byte[] onDisk = File.ReadAllBytes(Path.Join(store.Folder, "subscriptions.dat"));
        Assert.False(onDisk.AsSpan().IndexOf("Fabrikam"u8) >= 0);
        Assert.Equal("Fabrikam Music", Assert.Single(store.Load(out _)!.Subscriptions).Name);

        onDisk[^3] ^= 0x10;
        File.WriteAllBytes(Path.Join(store.Folder, "subscriptions.dat"), onDisk);
        Assert.Empty(store.Load(out string? problem)!.Subscriptions);
        Assert.Null(problem);
        Assert.Equal(onDisk, File.ReadAllBytes(Assert.Single(resets.Resets).SetAsidePath));
    }

    [Fact]
    public void RemindersAndShownIdsRoundTrip()
    {
        store.SaveReminders([new ScheduledReminder("r1", new DateOnly(2027, 1, 20), "Music renews tomorrow", "9.99 EUR on 21 January")]);
        store.SaveShownReminders(["r0", "r1"]);

        Assert.Equal("Music renews tomorrow", Assert.Single(store.LoadReminders()).Title);
        Assert.True(store.LoadShownReminders().SetEquals(["r0", "r1"]));
    }

    [Fact]
    public void CsvIsWrittenAndReadAsTheUserAndALinkIsNotWrittenThrough()
    {
        string exports = folder.CreateFolder("exports");
        string path = Path.Join(exports, "subscriptions.csv");
        string csv = SubscriptionCsv.Export([new Subscription { Name = "Music", Amount = 1, Currency = "EUR", NextDue = new DateOnly(2027, 2, 1) }]);

        store.WriteTextFile(path, csv);
        Assert.Equal(csv, store.ReadTextFile(path, SubscriptionCsv.MaximumCharacters));

        string target = folder.WriteText(@"outside\keep.txt", "keep");
        folder.CreateJunction(@"exports\linked", Path.GetDirectoryName(target)!);
        Assert.ThrowsAny<IOException>(() => store.WriteTextFile(Path.Join(exports, "linked", "keep.txt"), "overwritten"));
        Assert.Throws<UnsafeFileException>(() => store.ReadTextFile(Path.Join(exports, "linked", "keep.txt"), 100));
        Assert.Equal("keep", File.ReadAllText(target));
    }

    public void Dispose()
    {
        ((IDisposable)folder).Dispose();
    }
    #endregion
}
