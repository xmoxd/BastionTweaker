using System.Text.RegularExpressions;
using Bastion.Tests.Fixtures;

namespace Bastion.Tests.App;

/// <summary>
/// The vault page is left out of screen capture, but a flyout shown in a window of its own
/// would not be: the password and token generators show a secret in one. Every flyout on
/// the page is drawn inside the page's window instead, with a solid background, since
/// acrylic does not show inside the window.
/// </summary>
public sealed partial class VaultFlyoutTests
{
    [Fact]
    public void EveryFlyoutOnTheVaultPageStaysInsideTheWindow()
    {
        string xaml = File.ReadAllText(Path.Join(ResourceFileStrings.FindRepositoryRoot(), "src", "Bastion.App", "Views", "VaultPage.xaml"));
        List<string> flyouts = [.. FlyoutTag().Matches(xaml).Select(match => match.Value)];

        Assert.NotEmpty(flyouts);
        Assert.All(flyouts, flyout => Assert.Contains("ShouldConstrainToRootBounds=\"True\"", flyout, StringComparison.Ordinal));
        Assert.All(flyouts, flyout => Assert.Contains("PresenterStyle=\"{StaticResource Vault", flyout, StringComparison.Ordinal));
    }

    #region Static Methods
    [GeneratedRegex(@"<(?:MenuFlyout|Flyout)(?:\s[^>]*)?>", RegexOptions.None, 1000)]
    private static partial Regex FlyoutTag();
    #endregion
}
