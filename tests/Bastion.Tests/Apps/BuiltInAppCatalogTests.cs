using Bastion.Core.Enums;
using Bastion.Core.Models;
using Bastion.Core.Services;

namespace Bastion.Tests.Apps;

/// <summary>
/// The built-in apps list: exact package names only, the groups as designed, and the
/// packages Windows and other apps depend on never offered.
/// </summary>
public sealed class BuiltInAppCatalogTests
{
    #region Public Methods
    [Fact]
    public void EveryNameIsAnExactUniquePackageName()
    {
        List<string> names = BuiltInAppCatalog.Removable.Select(app => app.PackageName).Concat(BuiltInAppCatalog.NeverRemoved.Select(package => package.PackageName)).ToList();

        Assert.All(names, name => Assert.DoesNotContain(name, ch => ch == '*' || ch == '?' || ch == '_' || char.IsWhiteSpace(ch)));
        Assert.Equal(names.Count, names.Distinct(StringComparer.OrdinalIgnoreCase).Count());
    }

    [Fact]
    public void SuggestedAndYourChoiceAreTheDesignedApps()
    {
        Assert.Equal(["Clipchamp.Clipchamp", "Microsoft.BingNews", "Microsoft.MicrosoftSolitaireCollection", "Microsoft.WindowsFeedbackHub"], Group(BuiltInAppGroup.SuggestedToRemove));
        Assert.Equal(["Microsoft.GamingApp", "Microsoft.YourPhone"], Group(BuiltInAppGroup.YourChoice));
        Assert.Equal(22, Group(BuiltInAppGroup.Other).Count);
    }

    [Fact]
    public void NeverRemovedPackagesAreNeverOffered()
    {
        Assert.Equal(25, BuiltInAppCatalog.NeverRemoved.Count);
        Assert.All(BuiltInAppCatalog.NeverRemoved, package => Assert.Null(BuiltInAppCatalog.Find(package.PackageName)));
        Assert.DoesNotContain(BuiltInAppCatalog.Removable, app => BuiltInAppCatalog.IsNeverRemoved(app.PackageName));
    }

    [Theory]
    [InlineData("Microsoft.WindowsStore")]
    [InlineData("Microsoft.MicrosoftEdge.Stable")]
    [InlineData("Microsoft.Windows.Photos")]
    [InlineData("Microsoft.WindowsNotepad")]
    [InlineData("Microsoft.Paint")]
    [InlineData("Microsoft.WindowsCalculator")]
    [InlineData("Microsoft.ScreenSketch")]
    [InlineData("Microsoft.WindowsTerminal")]
    [InlineData("Microsoft.DesktopAppInstaller")]
    [InlineData("Microsoft.VCLibs.140.00")]
    [InlineData("Microsoft.UI.Xaml.2.8")]
    [InlineData("Microsoft.NET.Native.Framework.2.2")]
    [InlineData("Microsoft.Windows.ShellExperienceHost")]
    [InlineData("Microsoft.Windows.StartMenuExperienceHost")]
    [InlineData("Microsoft.SecHealthUI")]
    [InlineData("Microsoft.XboxIdentityProvider")]
    public void WindowsOwnAppsAreProtected(string packageName)
    {
        Assert.True(BuiltInAppCatalog.IsNeverRemoved(packageName));
        Assert.Null(BuiltInAppCatalog.Find(packageName));
    }

    [Fact]
    public void FindMatchesTheWholeNameOnly()
    {
        Assert.Equal("Clipchamp", BuiltInAppCatalog.Find("clipchamp.clipchamp")?.Name);
        Assert.Null(BuiltInAppCatalog.Find("Clipchamp"));
        Assert.Null(BuiltInAppCatalog.Find("Microsoft.Bing"));
        Assert.Null(BuiltInAppCatalog.Find("Microsoft.BingNews_8wekyb3d8bbwe"));
    }
    #endregion

    #region Static Methods
    private static List<string> Group(BuiltInAppGroup group)
    {
        return BuiltInAppCatalog.Removable.Where(app => app.Group == group).Select(app => app.PackageName).ToList();
    }
    #endregion
}
