using Bastion.Presentation.Models;

namespace Bastion.Presentation.Services;

/// <summary>
/// Chooses the accent colours for one theme so that every accent pair meets WCAG 2.2 AA,
/// starting from the shades WinUI uses by default and moving to the nearest shade that
/// passes.
///
/// Flow, for each role: list the seven shades by distance from WinUI's default for the
/// theme (ties go darker in Light and lighter in Dark); take the first that passes; if
/// none does, which happens when even the lightest shade of a very dark accent is too dark
/// for Dark, mix the closest shade towards white in Dark or black in Light, a tenth at a
/// time, until it passes. Text on an accent fill is black or white,
/// whichever contrasts more. The backgrounds are the page and card colours of the theme,
/// and a colour must pass against each of them.
/// </summary>
public static class AccentContrastSelector
{
    #region Constants
    private const int Dark2Index = 1;
    private const int Dark1Index = 2;
    private const int Light2Index = 5;
    private const int Light3Index = 6;
    private const double HoverOpacity = 0.9;
    private const double PressedOpacity = 0.8;
    private const double Opaque = 1.0;
    private const int MixSteps = 10;
    #endregion

    #region Static Methods
    public static AccentPalette Select(AccentShades shades, bool isDark, IReadOnlyList<RgbColor> backgrounds)
    {
        IReadOnlyList<RgbColor> ordered = shades.Ordered;

        // WinUI's defaults: accent fills are Dark 1 in Light and Light 2 in Dark; accent
        // text is Dark 2 in Light and Light 3 in Dark.
        IReadOnlyList<RgbColor> fillCandidates = ByDistance(ordered, isDark ? Light2Index : Dark1Index, isDark);
        IReadOnlyList<RgbColor> textCandidates = ByDistance(ordered, isDark ? Light3Index : Dark2Index, isDark);

        RgbColor toward = isDark ? RgbColor.White : RgbColor.Black;

        RgbColor buttonFill = Pick(fillCandidates, ButtonScore, ContrastCalculator.NormalText, toward);
        RgbColor textOnAccent = ContrastCalculator.BestTextOn(buttonFill);
        RgbColor toggleFill = Pick(fillCandidates, fill => Math.Min(MinimumAgainst(fill, backgrounds), ContrastCalculator.Ratio(ContrastCalculator.BestTextOn(fill), fill)), ContrastCalculator.LargeTextAndGraphics, toward);
        // The navigation indicator and progress rings and bars are graphics on the page.
        RgbColor graphic = Pick(fillCandidates, fill => MinimumAgainst(fill, backgrounds), ContrastCalculator.LargeTextAndGraphics, toward);
        RgbColor link = Pick(textCandidates, color => MinimumAgainst(color, backgrounds), ContrastCalculator.NormalText, toward);

        return new AccentPalette
        {
            ButtonFill = buttonFill,
            ButtonHoverOpacity = KeepsTextReadable(buttonFill, textOnAccent, HoverOpacity, backgrounds) ? HoverOpacity : Opaque,
            ButtonPressedOpacity = KeepsTextReadable(buttonFill, textOnAccent, PressedOpacity, backgrounds) ? PressedOpacity : Opaque,
            TextOnAccent = textOnAccent,
            ToggleFill = toggleFill,
            ToggleKnob = ContrastCalculator.BestTextOn(toggleFill),
            SelectionIndicator = graphic,
            ProgressIndicator = graphic,
            Link = link
        };
    }

    /// <summary>
    /// The shades ordered by how far they are from the default, nearest first.
    /// </summary>
    private static List<RgbColor> ByDistance(IReadOnlyList<RgbColor> ordered, int defaultIndex, bool isDark)
    {
        return Enumerable.Range(0, ordered.Count)
            .OrderBy(index => Math.Abs(index - defaultIndex))
            .ThenBy(index => isDark ? -index : index)
            .Select(index => ordered[index])
            .ToList();
    }

    /// <summary>
    /// The first candidate whose score reaches the minimum. When none does, the best-scoring
    /// candidate mixed towards white or black until it reaches it.
    /// </summary>
    private static RgbColor Pick(IReadOnlyList<RgbColor> candidates, Func<RgbColor, double> score, double minimum, RgbColor toward)
    {
        foreach (RgbColor candidate in candidates)
        {
            if (score(candidate) >= minimum)
                return candidate;
        }

        RgbColor best = candidates.OrderByDescending(score).First();
        RgbColor mixed = best;

        for (int step = 1; step <= MixSteps; step++)
        {
            mixed = RgbColor.Blend(toward, best, (double)step / MixSteps);

            if (score(mixed) >= minimum)
                return mixed;
        }

        return mixed;
    }

    /// <summary>
    /// How well black or white text reads on the fill at rest.
    /// </summary>
    private static double ButtonScore(RgbColor fill)
    {
        return ContrastCalculator.Ratio(ContrastCalculator.BestTextOn(fill), fill);
    }

    private static double MinimumAgainst(RgbColor color, IReadOnlyList<RgbColor> backgrounds)
    {
        return backgrounds.Min(background => ContrastCalculator.Ratio(color, background));
    }

    private static bool KeepsTextReadable(RgbColor fill, RgbColor text, double opacity, IReadOnlyList<RgbColor> backgrounds)
    {
        return backgrounds.All(background => ContrastCalculator.Ratio(text, RgbColor.Blend(fill, background, opacity)) >= ContrastCalculator.NormalText);
    }
    #endregion
}
