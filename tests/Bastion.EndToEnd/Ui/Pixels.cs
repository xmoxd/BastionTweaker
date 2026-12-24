using System.Drawing;
using FlaUI.Core.AutomationElements;

namespace Bastion.EndToEnd.Ui;

/// <summary>
/// What part of the screen looks like, for checks a person makes by eye: is the window
/// dark, can the text on a button be read. Contrast follows WCAG 2: (L1 + 0.05) / (L2 + 0.05)
/// of the relative luminances.
/// </summary>
public static class Pixels
{
    #region Static Methods
    public static Bitmap Capture(AutomationElement element)
    {
        Rectangle bounds = element.BoundingRectangle;

        if (bounds.Width <= 0 || bounds.Height <= 0)
            throw new Running.StepFailedException($"{BastionApp.Describe(element)} is not on the screen.");

        Bitmap bitmap = new Bitmap(bounds.Width, bounds.Height);
        using Graphics graphics = Graphics.FromImage(bitmap);
        graphics.CopyFromScreen(bounds.Location, Point.Empty, bounds.Size);
        return bitmap;
    }

    /// <summary>
    /// The average relative luminance of the picture, 0 for black and 1 for white.
    /// </summary>
    public static double AverageLuminance(Bitmap bitmap)
    {
        double total = 0;
        int count = 0;

        for (int y = 0; y < bitmap.Height; y += 4)
        {
            for (int x = 0; x < bitmap.Width; x += 4)
            {
                total += Luminance(bitmap.GetPixel(x, y));
                count++;
            }
        }

        return count == 0 ? 0 : total / count;
    }

    /// <summary>
    /// The most common colour (the background) and the colour that stands out most from it
    /// (the text), with their contrast ratio.
    /// </summary>
    public static (Color Background, Color Text, double Ratio) TextContrast(Bitmap bitmap)
    {
        Dictionary<int, int> counts = [];

        for (int y = 0; y < bitmap.Height; y++)
        {
            for (int x = 0; x < bitmap.Width; x++)
            {
                int argb = bitmap.GetPixel(x, y).ToArgb();
                counts[argb] = counts.GetValueOrDefault(argb) + 1;
            }
        }

        Color background = Color.FromArgb(counts.MaxBy(pair => pair.Value).Key);
        Color text = counts.Keys.Select(Color.FromArgb).MaxBy(color => Contrast(color, background));
        return (background, text, Contrast(text, background));
    }

    public static double Contrast(Color first, Color second)
    {
        double a = Luminance(first);
        double b = Luminance(second);
        return (Math.Max(a, b) + 0.05) / (Math.Min(a, b) + 0.05);
    }

    public static double Luminance(Color color)
    {
        return (0.2126 * Channel(color.R)) + (0.7152 * Channel(color.G)) + (0.0722 * Channel(color.B));
    }

    public static string Hex(Color color)
    {
        return $"#{color.R:X2}{color.G:X2}{color.B:X2}";
    }

    private static double Channel(byte value)
    {
        double channel = value / 255.0;
        return channel <= 0.03928 ? channel / 12.92 : Math.Pow((channel + 0.055) / 1.055, 2.4);
    }
    #endregion
}
