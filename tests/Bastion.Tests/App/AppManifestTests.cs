using System.Xml.Linq;
using Bastion.Tests.Fixtures;

namespace Bastion.Tests.App;

/// <summary>
/// Bastion changes services, tweaks and protected folders, so it must start with
/// administrator rights. The end-to-end tests start it from a runner that is already
/// elevated, which would hide a manifest that stopped asking; this test catches that.
/// The end-to-end suite also reads the manifest built into the published BastionTweaker.exe.
/// </summary>
public sealed class AppManifestTests
{
    #region Constants
    private const string ManifestPath = @"src\Bastion.App\app.manifest";
    private const string ProjectPath = @"src\Bastion.App\Bastion.App.csproj";
    #endregion

    #region Public Methods
    [Fact]
    public void TheAppAsksForAdministratorRightsWhenItStarts()
    {
        XDocument manifest = XDocument.Load(Path.Join(ResourceFileStrings.FindRepositoryRoot(), ManifestPath));
        XNamespace security = "urn:schemas-microsoft-com:asm.v3";

        List<XElement> levels = manifest.Descendants(security + "requestedExecutionLevel").ToList();

        XElement level = Assert.Single(levels);
        Assert.Equal("requireAdministrator", (string?)level.Attribute("level"));
        Assert.Equal("false", (string?)level.Attribute("uiAccess"));
    }

    [Fact]
    public void TheAppProjectBuildsThatManifestIntoTheExe()
    {
        XDocument project = XDocument.Load(Path.Join(ResourceFileStrings.FindRepositoryRoot(), ProjectPath));

        Assert.Contains(project.Descendants("ApplicationManifest"), element => string.Equals(element.Value, "app.manifest", StringComparison.Ordinal));
    }
    #endregion
}
