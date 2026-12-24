using System.Text.RegularExpressions;
using System.Xml.Linq;
using Bastion.Tests.Fixtures;

namespace Bastion.Tests.App;

/// <summary>
/// An InfoBar on a cached page kept the colours of the theme it was first drawn in, so
/// Vault's warnings stayed light in Dark. Every InfoBar now takes the implicit style that
/// applies its severity state again when it is shown or the theme changes; an InfoBar with
/// a style of its own would lose that.
/// </summary>
public sealed partial class InfoBarThemeTests
{
    #region Public Methods
    [Fact]
    public void EveryInfoBarFollowsTheThemeThroughTheImplicitStyle()
    {
        string root = ResourceFileStrings.FindRepositoryRoot();
        XDocument app = XDocument.Load(Path.Join(root, "src", "Bastion.App", "App.xaml"));
        XNamespace presentation = "http://schemas.microsoft.com/winfx/2006/xaml/presentation";
        XNamespace xaml = "http://schemas.microsoft.com/winfx/2006/xaml";

        XElement style = Assert.Single(app.Descendants(presentation + "Style"), s => (string?)s.Attribute("TargetType") == "InfoBar" && s.Attribute(xaml + "Key") == null);
        XElement setter = Assert.Single(style.Elements(presentation + "Setter"));
        Assert.Equal("controls:InfoBarTheme.FollowsTheme", (string?)setter.Attribute("Property"));
        Assert.Equal("True", (string?)setter.Attribute("Value"));

        List<string> infoBars = [.. Directory.EnumerateFiles(Path.Join(root, "src", "Bastion.App"), "*.xaml", SearchOption.AllDirectories)
            .Where(path => !path.Contains($"{Path.DirectorySeparatorChar}obj{Path.DirectorySeparatorChar}", StringComparison.Ordinal) && !path.Contains($"{Path.DirectorySeparatorChar}bin{Path.DirectorySeparatorChar}", StringComparison.Ordinal))
            .SelectMany(path => InfoBarTag().Matches(File.ReadAllText(path)).Select(match => match.Value))];

        Assert.NotEmpty(infoBars);
        Assert.All(infoBars, infoBar => Assert.DoesNotContain(" Style=", infoBar, StringComparison.Ordinal));
    }
    #endregion

    #region Static Methods
    [GeneratedRegex(@"<InfoBar(?:\s[^>]*)?>", RegexOptions.None, 1000)]
    private static partial Regex InfoBarTag();
    #endregion
}
