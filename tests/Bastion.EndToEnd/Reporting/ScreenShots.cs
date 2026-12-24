using System.Drawing;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace Bastion.EndToEnd.Reporting;

/// <summary>
/// Pictures of the test machine's screen for the report, one per step. Only ever taken
/// inside the test machine, where nothing on the screen is private.
/// </summary>
public static class ScreenShots
{
    #region Static Methods
    /// <summary>
    /// Saves the primary screen as a PNG and returns the path, or null when the desktop
    /// cannot be captured, for example while it is locked.
    /// </summary>
    public static string? Save(string folder, string name)
    {
        Rectangle bounds = Screen.PrimaryScreen?.Bounds ?? Rectangle.Empty;

        if (bounds.IsEmpty)
            return null;

        string path = Path.Join(folder, name + ".png");

        try
        {
            using Bitmap bitmap = new Bitmap(bounds.Width, bounds.Height);
            using (Graphics graphics = Graphics.FromImage(bitmap))
            {
                graphics.CopyFromScreen(bounds.Location, Point.Empty, bounds.Size);
            }

            bitmap.Save(path, ImageFormat.Png);
            return path;
        }
        catch (System.ComponentModel.Win32Exception)
        {
            return null;
        }
        catch (ExternalException)
        {
            return null;
        }
    }
    #endregion
}
