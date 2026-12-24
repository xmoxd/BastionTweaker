using Bastion.Presentation.Models;

namespace Bastion.Presentation.Services;

/// <summary>
/// The WCAG 2.2 contrast ratio between two colours: (lighter + 0.05) / (darker + 0.05) of
/// their relative luminance, from 1 to 1 (the same colour) to 21 to 1 (black on white).
/// </summary>
public static class ContrastCalculator
{
    #region Constants
    /// <summary>
    /// Normal text: WCAG 2.2 success criterion 1.4.3, level AA.
    /// </summary>
    public const double NormalText = 4.5;

    /// <summary>
    /// Large text, control outlines and icons: success criteria 1.4.3 and 1.4.11.
    /// </summary>
    public const double LargeTextAndGraphics = 3.0;

    private const double LinearThreshold = 0.04045;
    private const double LinearDivisor = 12.92;
    private const double GammaOffset = 0.055;
    private const double GammaDivisor = 1.055;
    private const double Gamma = 2.4;
    private const double RedWeight = 0.2126;
    private const double GreenWeight = 0.7152;
    private const double BlueWeight = 0.0722;
    private const double Flare = 0.05;
    #endregion

    #region Static Methods
    public static double RelativeLuminance(RgbColor color)
    {
        return (RedWeight * Linear(color.R)) + (GreenWeight * Linear(color.G)) + (BlueWeight * Linear(color.B));
    }

    public static double Ratio(RgbColor first, RgbColor second)
    {
        double firstLuminance = RelativeLuminance(first);
        double secondLuminance = RelativeLuminance(second);
        double lighter = Math.Max(firstLuminance, secondLuminance);
        double darker = Math.Min(firstLuminance, secondLuminance);
        return (lighter + Flare) / (darker + Flare);
    }

    /// <summary>
    /// Black or white, whichever stands out more against the background.
    /// </summary>
    public static RgbColor BestTextOn(RgbColor background)
    {
        return Ratio(RgbColor.Black, background) >= Ratio(RgbColor.White, background) ? RgbColor.Black : RgbColor.White;
    }

    private static double Linear(byte channel)
    {
        double value = channel / 255.0;
        return value <= LinearThreshold ? value / LinearDivisor : Math.Pow((value + GammaOffset) / GammaDivisor, Gamma);
    }
    #endregion
}
