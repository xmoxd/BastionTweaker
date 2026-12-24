using System.Text.RegularExpressions;
using Bastion.Presentation.Constants;
using Bastion.Presentation.Services;
using Bastion.Tests.Fixtures;

namespace Bastion.Tests.Presentation;

/// <summary>
/// Counts read naturally in English: one item is "1 item", never "1 items".
/// </summary>
public sealed class DisplayFormatterTests
{
    #region Constants
    private const string OneSuffix = "_One";
    #endregion

    #region Public Methods
    [Fact]
    public void ACountOfOneUsesTheSingularTextAndAnyOtherCountThePlural()
    {
        DisplayFormatter formatter = new DisplayFormatter(new ResourceFileStrings());

        Assert.Equal("Clean 1 item?", formatter.FormatPlural(1, StringKeys.CleanConfirmTitleOne, StringKeys.CleanConfirmTitle, 1));
        Assert.Equal("Clean 2 items?", formatter.FormatPlural(2, StringKeys.CleanConfirmTitleOne, StringKeys.CleanConfirmTitle, 2));
        Assert.Equal("Clean 0 items?", formatter.FormatPlural(0, StringKeys.CleanConfirmTitleOne, StringKeys.CleanConfirmTitle, 0));
    }

    [Fact]
    public void EverySingularTextHasAPluralTextAndUsesNoValueThePluralLacks()
    {
        ResourceFileStrings strings = new ResourceFileStrings();
        List<string> singular = strings.Texts.Keys.Where(key => key.EndsWith(OneSuffix, StringComparison.Ordinal)).ToList();

        Assert.NotEmpty(singular);
        Assert.All(singular, key =>
        {
            string plural = key[..^OneSuffix.Length];
            Assert.True(strings.Texts.ContainsKey(plural), $"'{key}' has no plural text '{plural}'.");
            Assert.Empty(Placeholders(strings.Texts[key]).Except(Placeholders(strings.Texts[plural])));
        });
    }
    #endregion

    #region Static Methods
    private static List<string> Placeholders(string text)
    {
        return Regex.Matches(text, @"\{\d+\}").Select(match => match.Value).Distinct().Order(StringComparer.Ordinal).ToList();
    }
    #endregion
}
