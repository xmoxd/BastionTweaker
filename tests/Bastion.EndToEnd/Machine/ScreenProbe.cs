using System.Drawing;

namespace Bastion.EndToEnd.Machine;

/// <summary>
/// What a screen capture program would record: the screen's pixels in a rectangle, and the
/// capture setting Windows holds for a window.
/// </summary>
public static class ScreenProbe
{
    #region Constants
    private const int Step = 8;
    private const int Tolerance = 24;
    private const int ClassNameLength = 256;
    #endregion

    #region Static Methods
    public static Bitmap Capture(Rectangle area)
    {
        Bitmap bitmap = new Bitmap(area.Width, area.Height);
        using Graphics graphics = Graphics.FromImage(bitmap);
        graphics.CopyFromScreen(area.Location, Point.Empty, area.Size);
        return bitmap;
    }

    public static bool IsExcludedFromCapture(IntPtr window)
    {
        return PersonalNativeMethods.GetWindowDisplayAffinity(window, out uint affinity) && affinity == PersonalNativeMethods.ExcludeFromCapture;
    }

    /// <summary>
    /// The visible top-level windows over the area, topmost first, down to and including the
    /// given window: each one's class, program and capture setting. No window text is read,
    /// so nothing shown in a window reaches the log.
    /// </summary>
    public static IReadOnlyList<string> WindowsOver(Rectangle area, IntPtr until)
    {
        List<string> found = [];
        char[] className = new char[ClassNameLength];

        PersonalNativeMethods.EnumWindows((window, parameter) =>
        {
            if (!PersonalNativeMethods.IsWindowVisible(window) || !PersonalNativeMethods.GetWindowRect(window, out PersonalNativeMethods.NativeRect rect))
                return true;

            Rectangle bounds = Rectangle.FromLTRB(rect.Left, rect.Top, rect.Right, rect.Bottom);

            if (!bounds.IntersectsWith(area))
                return true;

            int length = PersonalNativeMethods.GetClassNameW(window, className, className.Length);
            uint processId = PersonalNativeMethods.GetWindowThreadProcessId(window, out uint owner) == 0 ? 0 : owner;
            found.Add($"{new string(className, 0, Math.Max(length, 0))} of {ProgramName(processId)} at {bounds}, {(IsExcludedFromCapture(window) ? "left out of captures" : "captured")}");
            return window != until;
        }, IntPtr.Zero);

        return found;
    }

    /// <summary>
    /// The share of sampled pixels that differ between two captures of the same area.
    /// </summary>
    public static double Difference(Bitmap first, Bitmap second)
    {
        int width = Math.Min(first.Width, second.Width);
        int height = Math.Min(first.Height, second.Height);
        int samples = 0;
        int different = 0;

        for (int y = 0; y < height; y += Step)
        {
            for (int x = 0; x < width; x += Step)
            {
                Color a = first.GetPixel(x, y);
                Color b = second.GetPixel(x, y);
                samples++;

                if (Math.Abs(a.R - b.R) + Math.Abs(a.G - b.G) + Math.Abs(a.B - b.B) > Tolerance)
                    different++;
            }
        }

        return samples == 0 ? 0 : (double)different / samples;
    }

    private static string ProgramName(uint processId)
    {
        try
        {
            using System.Diagnostics.Process process = System.Diagnostics.Process.GetProcessById((int)processId);
            return process.ProcessName;
        }
        catch (ArgumentException)
        {
            return $"process {processId}";
        }
        catch (InvalidOperationException)
        {
            return $"process {processId}";
        }
    }
    #endregion
}
