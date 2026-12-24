namespace Bastion.Presentation.Models;

/// <summary>
/// The accent colours chosen for one theme so that every pair meets WCAG 2.2 AA:
/// text on accent buttons at 4.5 to 1 at rest, hover and pressed; links at 4.5 to 1 on
/// page and card backgrounds; the toggle switch, the navigation indicator and progress
/// rings and bars at 3 to 1.
/// </summary>
public sealed record AccentPalette
{
    #region Properties
    public required RgbColor ButtonFill { get; init; }

    /// <summary>
    /// The opacity of the button fill under the pointer; 1 when the usual 0.9 would let
    /// the text fall below 4.5 to 1.
    /// </summary>
    public required double ButtonHoverOpacity { get; init; }

    /// <summary>
    /// The opacity of the button fill while pressed; 1 when the usual 0.8 would let the
    /// text fall below 4.5 to 1.
    /// </summary>
    public required double ButtonPressedOpacity { get; init; }

    /// <summary>
    /// Text and icons on the accent fill: black or white.
    /// </summary>
    public required RgbColor TextOnAccent { get; init; }

    public required RgbColor ToggleFill { get; init; }

    /// <summary>
    /// The knob of a toggle switch that is on: black or white.
    /// </summary>
    public required RgbColor ToggleKnob { get; init; }

    public required RgbColor SelectionIndicator { get; init; }

    /// <summary>
    /// The moving part of progress rings and bars, at 3 to 1 on page and card backgrounds.
    /// </summary>
    public required RgbColor ProgressIndicator { get; init; }

    public required RgbColor Link { get; init; }
    #endregion
}
