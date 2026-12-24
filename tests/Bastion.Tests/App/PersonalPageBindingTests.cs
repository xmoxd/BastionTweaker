using System.Text.RegularExpressions;
using Bastion.Tests.Fixtures;

namespace Bastion.Tests.App;

/// <summary>
/// The Vault and Subscriptions editors save with a button. A text box bound two-way with
/// the default trigger hands its text to the view model only when it loses focus, which
/// can come after the button's command has run, so the last field typed was saved empty
/// ("Write the note." for a note that had been written). The end-to-end run found it;
/// this test keeps every two-way text binding on those pages updating as the user types.
/// </summary>
public sealed partial class PersonalPageBindingTests
{
    #region Constants
    private const string ViewsFolder = @"src\Bastion.App\Views";
    #endregion

    #region Public Methods
    [Theory]
    [InlineData("VaultPage.xaml")]
    [InlineData("SubscriptionsPage.xaml")]
    public void EveryTwoWayTextBindingUpdatesAsTheUserTypes(string page)
    {
        string xaml = File.ReadAllText(Path.Join(ResourceFileStrings.FindRepositoryRoot(), ViewsFolder, page));
        List<string> bindings = TwoWayTextBinding().Matches(xaml).Select(match => match.Value).ToList();

        Assert.NotEmpty(bindings);
        Assert.All(bindings, binding => Assert.Contains("UpdateSourceTrigger=PropertyChanged", binding, StringComparison.Ordinal));
    }
    #endregion

    #region Partial Methods
    [GeneratedRegex(@"Text=""\{x:Bind [^}]*Mode=TwoWay[^}]*\}""", RegexOptions.None, 1000)]
    private static partial Regex TwoWayTextBinding();
    #endregion
}
