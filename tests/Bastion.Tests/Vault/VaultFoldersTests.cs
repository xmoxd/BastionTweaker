using System.Text;
using Bastion.Vault.Enums;
using Bastion.Vault.Format;
using Bastion.Vault.Model;
using Bastion.Vault.Services;

namespace Bastion.Tests.Vault;

/// <summary>
/// Vault folders: kept when the vault opens again, renamed, moved and deleted with what is
/// inside them, names that cannot be used, and vaults written before folders existed.
/// </summary>
public sealed class VaultFoldersTests : IDisposable
{
    #region Fields
    private readonly VaultFixture vault = new VaultFixture();
    #endregion

    #region Public Methods
    [Fact]
    public void FoldersAndTheItemsInThemAreKeptWhenTheVaultOpensAgain()
    {
        vault.Create();
        vault.Store.CreateFolder(string.Empty, "Work");
        vault.Store.CreateFolder("Work", "Clients");
        vault.Store.CreateFolder(string.Empty, "Shopping");
        VaultIndexEntry entry = vault.AddPassword("Contoso portal", "alex@contoso.example", "Sample-Portal-Secret");
        vault.Store.MoveItems([entry.Id], "work/clients");
        vault.Store.Lock();

        using VaultStore reopened = vault.Reopen();
        reopened.Unlock(VaultFixture.Password);

        Assert.Equal(["Shopping", "Work", "Work/Clients"], reopened.Session!.Folders);
        Assert.Equal("Work/Clients", Assert.Single(reopened.Session.Entries).Folder);
        using VaultItem item = reopened.Open(entry.Id);
        Assert.Equal("Work/Clients", item.Folder);
        Assert.False(Contains(vault.Storage.Vault!, "Clients"));
        Assert.False(Contains(vault.Storage.Vault!, "Shopping"));
    }

    [Fact]
    public void RenamingAFolderRenamesWhatIsInsideItAndKeepsWhenItemsLastChanged()
    {
        vault.Create();
        vault.Store.CreateFolder(string.Empty, "Work");
        vault.Store.CreateFolder("Work", "Clients");
        VaultIndexEntry entry = vault.AddPassword("Fabrikam", "alex", "Sample-Fabrikam-Secret");
        vault.Store.MoveItems([entry.Id], "Work/Clients");
        DateTimeOffset changed = vault.Store.Session!.Entry(entry.Id)!.UpdatedAt;
        vault.Time.Advance(TimeSpan.FromDays(2));

        Assert.Equal("Office", vault.Store.RenameFolder("Work", "Office"));
        Assert.Equal(["Office", "Office/Clients"], vault.Store.Session.Folders);
        Assert.Equal("Office/Clients", vault.Store.Session.Entry(entry.Id)!.Folder);
        Assert.Equal(changed, vault.Store.Session.Entry(entry.Id)!.UpdatedAt);

        // Only the case changes: the new spelling is kept, not snapped back to the old one.
        Assert.Equal("office", vault.Store.RenameFolder("Office", "office"));
        Assert.Equal(["office", "office/Clients"], vault.Store.Session.Folders);
        Assert.Equal("office/Clients", vault.Store.Session.Entry(entry.Id)!.Folder);
    }

    [Fact]
    public void DeletingAFolderMovesItsItemsAndFoldersUpOneLevelAndDeletesNothing()
    {
        vault.Create();
        vault.Store.CreateFolder(string.Empty, "Clients");
        vault.Store.CreateFolder(string.Empty, "Work");
        vault.Store.CreateFolder("Work", "Clients");
        vault.Store.CreateFolder("Work", "Old");
        VaultIndexEntry inWork = vault.AddPassword("Contoso mail", "alex", "Sample-Mail-Secret");
        VaultIndexEntry inClients = vault.AddPassword("Fabrikam", "alex", "Sample-Fabrikam-Secret");
        vault.Store.MoveItems([inWork.Id], "Work");
        vault.Store.MoveItems([inClients.Id], "Work/Clients");

        vault.Store.DeleteFolder("Work");

        Assert.Equal(["Clients", "Old"], vault.Store.Session!.Folders);
        Assert.Equal(string.Empty, vault.Store.Session.Entry(inWork.Id)!.Folder);
        Assert.Equal("Clients", vault.Store.Session.Entry(inClients.Id)!.Folder);
        Assert.Equal(2, vault.Store.Session.Entries.Count);
    }

    [Fact]
    public void AFolderCannotMoveIntoItselfOrOntoAFolderOfTheSameName()
    {
        vault.Create();
        vault.Store.CreateFolder(string.Empty, "Work");
        vault.Store.CreateFolder("Work", "Clients");
        vault.Store.CreateFolder(string.Empty, "Clients");
        vault.Store.CreateFolder(string.Empty, "Shopping");

        Assert.Throws<InvalidOperationException>(() => vault.Store.MoveFolder("Work", "Work/Clients"));
        Assert.Throws<InvalidOperationException>(() => vault.Store.MoveFolder("Work/Clients", string.Empty));
        Assert.Throws<InvalidOperationException>(() => vault.Store.RenameFolder("Shopping", "clients"));
        Assert.Equal("Work/Shopping", vault.Store.MoveFolder("Shopping", "Work"));
        Assert.Equal(["Clients", "Work", "Work/Clients", "Work/Shopping"], vault.Store.Session!.Folders);
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("Work/Clients")]
    [InlineData("tab\tname")]
    public void ANameThatCannotBeAFolderIsRefused(string name)
    {
        vault.Create();

        Assert.Throws<ArgumentException>(() => vault.Store.CreateFolder(string.Empty, name));
        Assert.Empty(vault.Store.Session!.Folders);
    }

    [Fact]
    public void AFolderNameIsTrimmedAndTheSameNameInAnotherCaseIsTheSameFolder()
    {
        vault.Create();

        Assert.Equal("Work", vault.Store.CreateFolder(string.Empty, "  Work "));
        Assert.Equal("Work", vault.Store.CreateFolder(string.Empty, "work"));
        Assert.Throws<ArgumentException>(() => vault.Store.CreateFolder(string.Empty, new string('x', VaultFolders.MaximumNameLength + 1)));
        Assert.Throws<KeyNotFoundException>(() => vault.Store.CreateFolder("Shopping", "Gifts"));
        Assert.Equal(["Work"], vault.Store.Session!.Folders);
    }

    [Fact]
    public void AnIndexAndItemsWrittenBeforeFoldersExistedStillOpenInNoFolder()
    {
        Guid id = Guid.NewGuid();
        string oldIndex = $"[{{\"id\":\"{id}\",\"type\":\"Password\",\"title\":\"Contoso\",\"revision\":1,\"digest\":\"00\"}}]";

        VaultIndexContents contents = IndexCodec.Read(Encoding.UTF8.GetBytes(oldIndex));

        Assert.Equal(string.Empty, Assert.Single(contents.Entries).Folder);
        Assert.Empty(contents.Folders);

        using VaultItem item = new VaultItem { Id = id, Type = VaultItemType.Password, Title = "Contoso" };
        ByteWriter writer = new ByteWriter(256);
        ItemCodec.Write(item, writer);
        byte[] firstVersion = writer.ToArray()[..^sizeof(uint)];
        firstVersion[0] = 1;

        using VaultItem read = ItemCodec.Read(id, firstVersion);
        Assert.Equal("Contoso", read.Title);
        Assert.Equal(string.Empty, read.Folder);
    }

    [Theory]
    [InlineData("{\"version\":2,\"entries\":[],\"folders\":[\"Work//Clients\"]}")]
    [InlineData("{\"version\":2,\"entries\":[],\"folders\":[\" Work\"]}")]
    [InlineData("{\"version\":3,\"entries\":[],\"folders\":[]}")]
    [InlineData("{\"version\":2,\"folders\":[]}")]
    public void AnIndexWithAFolderThatCannotBeIsRefused(string json)
    {
        Assert.Throws<VaultFormatException>(() => IndexCodec.Read(Encoding.UTF8.GetBytes(json)));
    }

    [Fact]
    public void AFolderHoldingAnotherIsAddedWhenOnlyTheInnerOneIsListed()
    {
        Assert.Equal(["Work", "Work/Clients", "Work/Clients/2026"], VaultFolders.Complete(["Work/Clients/2026"]));
        Assert.Equal("Archive/Clients", VaultFolders.Rebase("Work/Clients", "Work", "Archive"));
        Assert.Equal("Clients", VaultFolders.Rebase("Work/Clients", "Work", string.Empty));
        Assert.True(VaultFolders.IsInside("Work/Clients", "work"));
        Assert.False(VaultFolders.IsInside("Workshop", "Work"));
    }

    public void Dispose()
    {
        vault.Dispose();
    }
    #endregion

    #region Static Methods
    private static bool Contains(byte[] haystack, string text)
    {
        return haystack.AsSpan().IndexOf(Encoding.UTF8.GetBytes(text)) >= 0;
    }
    #endregion
}
