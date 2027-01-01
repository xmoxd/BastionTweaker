using Microsoft.UI.Xaml.Media;
using Windows.UI;

namespace Bastion.App.Controls;

/// <summary>
/// The colours that tell subscriptions apart in the list, the calendar and the payments.
/// Each is a middle tone that reads on light and dark: solid for bars and dots, and as a
/// tint behind text in the theme's own text colour.
/// </summary>
public static class SubscriptionColors
{
    #region Constants
    private const double TileOpacity = 0.14;
    private const double ChipOpacity = 0.32;
    private const byte Opaque = 255;
    #endregion

    #region Static Fields
    private static readonly Color[] palette =
    [
        Color.FromArgb(Opaque, 0x3B, 0x82, 0xF6),
        Color.FromArgb(Opaque, 0x14, 0xB8, 0xA6),
        Color.FromArgb(Opaque, 0xF5, 0x9E, 0x0B),
        Color.FromArgb(Opaque, 0x8B, 0x5C, 0xF6),
        Color.FromArgb(Opaque, 0xEC, 0x48, 0x99),
        Color.FromArgb(Opaque, 0x22, 0xC5, 0x5E),
        Color.FromArgb(Opaque, 0xEF, 0x44, 0x44),
        Color.FromArgb(Opaque, 0x63, 0x66, 0xF1),
        Color.FromArgb(Opaque, 0x06, 0xB6, 0xD4),
        Color.FromArgb(Opaque, 0x84, 0xCC, 0x16)
    ];
    #endregion

    #region Static Methods
    public static Brush Solid(int index)
    {
        return Brush(index, 1);
    }

    /// <summary>
    /// The light wash behind a card or a day; nothing for an index below zero.
    /// </summary>
    public static Brush Tile(int index)
    {
        return Brush(index, TileOpacity);
    }

    /// <summary>
    /// The stronger wash behind a name or an initial.
    /// </summary>
    public static Brush Chip(int index)
    {
        return Brush(index, ChipOpacity);
    }

    private static SolidColorBrush Brush(int index, double opacity)
    {
        return new SolidColorBrush(palette[Math.Max(index, 0) % palette.Length]) { Opacity = index < 0 ? 0 : opacity };
    }
    #endregion
}
