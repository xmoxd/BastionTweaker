using Bastion.Presentation.Models;
using Bastion.Presentation.Services;

namespace Bastion.Tests.Presentation;

/// <summary>
/// Accent colours meet WCAG 2.2 AA in both themes, whatever accent Windows uses: text on
/// accent buttons at rest, hover and pressed and links on page and card backgrounds at 4.5
/// to 1; the toggle switch, its knob and the navigation indicator at 3 to 1. Shades are
/// derived here the way Windows does it, by mixing the accent towards white and black.
/// </summary>
public sealed class AccentContrastTests
{
    #region Static Fields
    private static readonly RgbColor[] lightBackgrounds = [RgbColor.Parse("#F3F3F3"), RgbColor.Parse("#FFFFFF")];
    private static readonly RgbColor[] darkBackgrounds = [RgbColor.Parse("#202020"), RgbColor.Parse("#2C2C2C")];
    #endregion

    #region Public Methods
    [Theory]
    [InlineData("#744DA9", "#FFFFFF", 6.2, 3.4)]
    [InlineData("#FFB900", "#000000", 1.7, 12.2)]
    [InlineData("#1B1B3A", "#FFFFFF", 16.6, 1.3)]
    [InlineData("#005FB8", "#FFFFFF", 6.3, 3.3)]
    [InlineData("#60CDFF", "#000000", 1.8, 11.7)]
    public void TheRatiosMatchTheFoundationsExamples(string accent, string bestText, double onWhite, double onBlack)
    {
        RgbColor color = RgbColor.Parse(accent);

        Assert.Equal(RgbColor.Parse(bestText), ContrastCalculator.BestTextOn(color));
        Assert.Equal(onWhite, Math.Round(ContrastCalculator.Ratio(RgbColor.White, color), 1));
        Assert.Equal(onBlack, Math.Round(ContrastCalculator.Ratio(RgbColor.Black, color), 1));
    }

    [Fact]
    public void BlackOnWhiteIsTwentyOneToOneAndAColourOnItselfIsOne()
    {
        Assert.Equal(21.0, ContrastCalculator.Ratio(RgbColor.Black, RgbColor.White), 3);
        Assert.Equal(1.0, ContrastCalculator.Ratio(RgbColor.Parse("#744DA9"), RgbColor.Parse("#744DA9")), 3);
    }

    [Theory]
    [InlineData("#744DA9", false)]
    [InlineData("#744DA9", true)]
    [InlineData("#FFB900", false)]
    [InlineData("#FFB900", true)]
    [InlineData("#1B1B3A", false)]
    [InlineData("#1B1B3A", true)]
    [InlineData("#0078D4", false)]
    [InlineData("#0078D4", true)]
    public void EveryAccentPairPassesInBothThemes(string accent, bool isDark)
    {
        AssertEveryPairPasses(ShadesOf(RgbColor.Parse(accent)), isDark);
    }

    /// <summary>
    /// Windows can spread a dark accent so that all seven shades are dark: here even Light 3
    /// is only 2.4 to 1 on Dark's cards. Mixing towards white has to make up the rest.
    /// </summary>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void AnAccentWhoseShadesAreAllDarkStillPassesInBothThemes(bool isDark)
    {
        AccentShades shades = new AccentShades(RgbColor.Parse("#11091F"), RgbColor.Parse("#21113B"), RgbColor.Parse("#2C174E"), RgbColor.Parse("#371D62"), RgbColor.Parse("#422276"), RgbColor.Parse("#4D2889"), RgbColor.Parse("#5C30A5"));

        AssertEveryPairPasses(shades, isDark);
    }

    [Fact]
    public void PurpleKeepsWinUisDefaultShadeWithWhiteTextInLight()
    {
        AccentShades shades = ShadesOf(RgbColor.Parse("#744DA9"));

        AccentPalette palette = AccentContrastSelector.Select(shades, false, lightBackgrounds);

        Assert.Equal((shades.Dark1, RgbColor.White), (palette.ButtonFill, palette.TextOnAccent));
        Assert.Equal(shades.Dark2, palette.Link);
    }

    [Fact]
    public void YellowGetsBlackTextAndADarkerLinkInLight()
    {
        AccentShades shades = ShadesOf(RgbColor.Parse("#FFB900"));

        AccentPalette palette = AccentContrastSelector.Select(shades, false, lightBackgrounds);

        Assert.Equal(RgbColor.Black, palette.TextOnAccent);
        Assert.NotEqual(shades.Dark2, palette.Link);
        Assert.True(ContrastCalculator.RelativeLuminance(palette.Link) < ContrastCalculator.RelativeLuminance(shades.Dark2));
    }

    [Fact]
    public void AVeryDarkAccentMovesToALighterShadeInDark()
    {
        AccentShades shades = ShadesOf(RgbColor.Parse("#1B1B3A"));

        AccentPalette palette = AccentContrastSelector.Select(shades, true, darkBackgrounds);

        Assert.NotEqual(shades.Accent, palette.SelectionIndicator);
        Assert.True(ContrastCalculator.RelativeLuminance(palette.Link) > ContrastCalculator.RelativeLuminance(shades.Accent));
    }
    [Theory]
    [InlineData("#FFB900", false)]
    [InlineData("#1B1B3A", true)]
    public void ProgressRingsAndBarsMoveOffAnAccentTooFaintForThePage(string accent, bool isDark)
    {
        AccentShades shades = ShadesOf(RgbColor.Parse(accent));
        RgbColor[] backgrounds = isDark ? darkBackgrounds : lightBackgrounds;
        Assert.Contains(backgrounds, background => ContrastCalculator.Ratio(shades.Accent, background) < ContrastCalculator.LargeTextAndGraphics);

        AccentPalette palette = AccentContrastSelector.Select(shades, isDark, backgrounds);

        Assert.NotEqual(shades.Accent, palette.ProgressIndicator);
        Assert.All(backgrounds, background => Assert.True(ContrastCalculator.Ratio(palette.ProgressIndicator, background) >= ContrastCalculator.LargeTextAndGraphics));
    }
    #endregion

    #region Static Methods
    private static void AssertEveryPairPasses(AccentShades shades, bool isDark)
    {
        RgbColor[] backgrounds = isDark ? darkBackgrounds : lightBackgrounds;

        AccentPalette palette = AccentContrastSelector.Select(shades, isDark, backgrounds);

        Assert.True(ContrastCalculator.Ratio(palette.TextOnAccent, palette.ButtonFill) >= ContrastCalculator.NormalText, $"Button text {palette.TextOnAccent} on {palette.ButtonFill}");

        foreach (RgbColor background in backgrounds)
        {
            Assert.True(ContrastCalculator.Ratio(palette.TextOnAccent, RgbColor.Blend(palette.ButtonFill, background, palette.ButtonHoverOpacity)) >= ContrastCalculator.NormalText, "Hover");
            Assert.True(ContrastCalculator.Ratio(palette.TextOnAccent, RgbColor.Blend(palette.ButtonFill, background, palette.ButtonPressedOpacity)) >= ContrastCalculator.NormalText, "Pressed");
            Assert.True(ContrastCalculator.Ratio(palette.Link, background) >= ContrastCalculator.NormalText, $"Link {palette.Link} on {background}");
            Assert.True(ContrastCalculator.Ratio(palette.ToggleFill, background) >= ContrastCalculator.LargeTextAndGraphics, $"Toggle {palette.ToggleFill} on {background}");
            Assert.True(ContrastCalculator.Ratio(palette.SelectionIndicator, background) >= ContrastCalculator.LargeTextAndGraphics, $"Indicator {palette.SelectionIndicator} on {background}");
            Assert.True(ContrastCalculator.Ratio(palette.ProgressIndicator, background) >= ContrastCalculator.LargeTextAndGraphics, $"Progress {palette.ProgressIndicator} on {background}");
        }

        Assert.True(ContrastCalculator.Ratio(palette.ToggleKnob, palette.ToggleFill) >= ContrastCalculator.LargeTextAndGraphics, "Toggle knob");
    }

    /// <summary>
    /// Shades the way Windows spreads them: three steps towards black, three towards white.
    /// </summary>
    private static AccentShades ShadesOf(RgbColor accent)
    {
        RgbColor dark3 = RgbColor.Blend(accent, RgbColor.Black, 0.40);
        RgbColor dark2 = RgbColor.Blend(accent, RgbColor.Black, 0.60);
        RgbColor dark1 = RgbColor.Blend(accent, RgbColor.Black, 0.80);
        RgbColor light1 = RgbColor.Blend(accent, RgbColor.White, 0.80);
        RgbColor light2 = RgbColor.Blend(accent, RgbColor.White, 0.60);
        RgbColor light3 = RgbColor.Blend(accent, RgbColor.White, 0.40);
        return new AccentShades(dark3, dark2, dark1, accent, light1, light2, light3);
    }
    #endregion
}
