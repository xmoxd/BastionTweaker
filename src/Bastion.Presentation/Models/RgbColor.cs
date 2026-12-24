using System.Globalization;

namespace Bastion.Presentation.Models;

/// <summary>
/// An opaque colour, independent of any UI framework, for contrast calculations.
/// </summary>
public readonly record struct RgbColor(byte R, byte G, byte B)
{
    #region Static Fields
    public static readonly RgbColor Black = new RgbColor(0, 0, 0);

    public static readonly RgbColor White = new RgbColor(255, 255, 255);
    #endregion

    #region Override Methods
    public override string ToString()
    {
        return string.Create(CultureInfo.InvariantCulture, $"#{R:X2}{G:X2}{B:X2}");
    }
    #endregion

    #region Static Methods
    /// <summary>
    /// Reads "#RRGGBB".
    /// </summary>
    public static RgbColor Parse(string hex)
    {
        string digits = hex.TrimStart('#');

        if (digits.Length != 6)
            throw new FormatException($"'{hex}' is not a #RRGGBB colour.");

        return new RgbColor(byte.Parse(digits[..2], NumberStyles.HexNumber, CultureInfo.InvariantCulture), byte.Parse(digits[2..4], NumberStyles.HexNumber, CultureInfo.InvariantCulture), byte.Parse(digits[4..], NumberStyles.HexNumber, CultureInfo.InvariantCulture));
    }

    /// <summary>
    /// The colour seen when <paramref name="foreground"/> is drawn at the given opacity
    /// over <paramref name="background"/>.
    /// </summary>
    public static RgbColor Blend(RgbColor foreground, RgbColor background, double opacity)
    {
        return new RgbColor(Mix(foreground.R, background.R, opacity), Mix(foreground.G, background.G, opacity), Mix(foreground.B, background.B, opacity));
    }

    private static byte Mix(byte foreground, byte background, double opacity)
    {
        return (byte)Math.Round((foreground * opacity) + (background * (1 - opacity)));
    }
    #endregion
}
