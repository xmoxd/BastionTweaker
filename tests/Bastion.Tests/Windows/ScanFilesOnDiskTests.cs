using Bastion.Tests.Fixtures;
using Bastion.Vault.Model;
using Bastion.Vault.Services;
using Bastion.Windows.Secrets;
using Bastion.Windows.UserFiles;

namespace Bastion.Tests.Windows;

/// <summary>
/// The exposed-secret scan on real folders: linked folders and files are not entered or
/// read, and deleting an original never reaches past a link.
/// </summary>
public sealed class ScanFilesOnDiskTests : IDisposable
{
    #region Fields
    private readonly TemporaryFolder folder = new TemporaryFolder();
    private readonly WindowsScanFileSource source = new WindowsScanFileSource(new CurrentUserRights());
    #endregion

    #region Public Methods
    [Fact]
    public void TheScanDoesNotEnterALinkedFolder()
    {
        string documents = folder.CreateFolder("Documents");
        folder.CreateFile(@"Documents\keys\deploy.pfx", 10);
        folder.CreateFile(@"outside\private.pem", 10);
        folder.CreateJunction(@"Documents\shortcut", folder.PathOf("outside"));

        List<ExposedSecretFinding> findings = new ExposedSecretScanner(source).Scan([documents], new HashSet<string>(), null, TestContext.Current.CancellationToken);

        ExposedSecretFinding finding = Assert.Single(findings);
        Assert.EndsWith(@"keys\deploy.pfx", finding.Path, StringComparison.Ordinal);
    }

    [Fact]
    public void DeletingAnOriginalRemovesOnlyThatFile()
    {
        string documents = folder.CreateFolder("Documents");
        string key = folder.WriteText(@"Documents\server.key", "fake key");
        string other = folder.WriteText(@"Documents\notes.txt", "keep");

        using (StreamReader reader = new StreamReader(source.OpenFile(key, documents)))
            Assert.Equal("fake key", reader.ReadToEnd());

        Assert.Null(source.Delete(key, documents));

        Assert.False(File.Exists(key));
        Assert.True(File.Exists(other));
    }

    [Fact]
    public void APathThroughALinkIsNeitherReadNorDeleted()
    {
        string documents = folder.CreateFolder("Documents");
        string target = folder.WriteText(@"outside\private.pem", "outside");
        folder.CreateJunction(@"Documents\shortcut", folder.PathOf("outside"));
        string throughLink = Path.Join(documents, "shortcut", "private.pem");

        Assert.Null(source.ReadText(throughLink, documents, 1024));
        Assert.Throws<UnsafeFileException>(() => source.OpenFile(throughLink, documents));
        Assert.NotNull(source.Delete(throughLink, documents));
        Assert.Equal("outside", File.ReadAllText(target));
    }

    public void Dispose()
    {
        ((IDisposable)folder).Dispose();
    }
    #endregion
}
