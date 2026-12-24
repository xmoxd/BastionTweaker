using System.Security.Cryptography;
using System.Text;
using Bastion.Tests.Fixtures;
using Bastion.Windows.Install;

namespace Bastion.Tests.Install;

/// <summary>
/// The installed folder against the build's file list: an extra file is reported, except
/// the setup program's own uninstaller in the Uninstall folder, and the list reads as
/// sha256sum writes it.
/// </summary>
public sealed class PackageVerifierTests : IDisposable
{
    #region Fields
    private readonly TemporaryFolder folder = new TemporaryFolder();
    private readonly string installed;
    #endregion

    public PackageVerifierTests()
    {
        installed = Path.Join(folder.Root, "Program Files", "Bastion Tweaker");
        Write("Bastion.exe", "app host");
        Write("Bastion.dll", "app");
        Write("Bastion.Agent.exe", "agent host");
        Write(@"Assets\Bastion.png", "icon");
    }

    #region Public Methods
    [Fact]
    public void AFolderThatMatchesTheListPasses()
    {
        Assert.Null(PackageVerifier.FindMismatch(installed, ManifestOf(installed)));
    }

    [Fact]
    public void TheSetupProgramsUninstallerIsAllowed()
    {
        IntegrityManifest manifest = ManifestOf(installed);
        Write(@"Uninstall\unins000.exe", "uninstaller");
        Write(@"Uninstall\unins000.dat", "log");
        Write(@"Uninstall\unins001.msg", "messages");

        Assert.Null(PackageVerifier.FindMismatch(installed, manifest));
    }

    [Theory]
    [InlineData(@"version.dll")]
    [InlineData(@"unins000.exe")]
    [InlineData(@"Uninstall\version.dll")]
    [InlineData(@"Uninstall\unins000.dll")]
    [InlineData(@"Uninstall\unins0000.exe")]
    [InlineData(@"Uninstall\uninsabc.exe")]
    [InlineData(@"Uninstall\unins000.exe.exe")]
    [InlineData(@"Uninstall\More\unins000.exe")]
    [InlineData(@"Assets\Uninstall\unins000.exe")]
    public void AnyOtherExtraFileIsReported(string relativePath)
    {
        IntegrityManifest manifest = ManifestOf(installed);
        Write(relativePath, "side-loaded");

        Assert.Equal($"{relativePath} is not part of this build.", PackageVerifier.FindMismatch(installed, manifest));
    }

    [Fact]
    public void AChangedFileIsNamed()
    {
        IntegrityManifest manifest = ManifestOf(installed);
        Write("Bastion.Agent.exe", "changed after the build");

        Assert.Equal("Bastion.Agent.exe does not match this build.", PackageVerifier.FindMismatch(installed, manifest));
    }

    [Theory]
    [InlineData(@"..\Bastion.exe")]
    [InlineData(@"C:\Windows\System32\evil.dll")]
    [InlineData(@"Assets\..\..\evil.dll")]
    [InlineData(@"Bastion.exe:stream")]
    [InlineData(@"\Bastion.exe")]
    public void AListNamingAPathOutsideTheFolderIsRejected(string relativePath)
    {
        string line = $"{new string('a', 64)}  {relativePath}";

        Assert.Null(IntegrityManifest.Parse(line));
    }

    [Fact]
    public void TheListReadsAsSha256sumWritesIt()
    {
        string hash = Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes("agent host")));

        IntegrityManifest? manifest = IntegrityManifest.Parse($"{hash}  Bastion.Agent.exe\r\n{hash.ToUpperInvariant()}  Assets/Bastion.png\n");

        Assert.NotNull(manifest);
        Assert.Equal(hash, manifest.Files["bastion.agent.exe"]);
        Assert.Equal(hash, manifest.Files[@"Assets\Bastion.png"]);
    }

    [Fact]
    public void AFolderOthersCanChangeFailsTheInstalledFolderCheck()
    {
        // A temporary folder belongs to the user running the tests, not to the
        // Administrators group, and the user can change it.
        string? problem = InstalledFolderCheck.FindProblem(installed);

        Assert.NotNull(problem);
        Assert.False(string.IsNullOrWhiteSpace(problem));
    }
    #endregion

    #region Private Methods
    private void Write(string relativePath, string text)
    {
        string path = Path.Join(installed, relativePath);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllText(path, text);
    }
    #endregion

    #region Interface Implementations
    void IDisposable.Dispose()
    {
        ((IDisposable)folder).Dispose();
    }
    #endregion

    #region Static Methods
    private static IntegrityManifest ManifestOf(string folder)
    {
        Dictionary<string, string> files = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);

        foreach (string path in Directory.EnumerateFiles(folder, "*", SearchOption.AllDirectories))
            files[Path.GetRelativePath(folder, path)] = IntegrityManifest.HashFile(path);

        return new IntegrityManifest(files);
    }
    #endregion
}
