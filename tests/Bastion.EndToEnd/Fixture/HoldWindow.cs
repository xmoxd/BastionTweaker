using System.Drawing;
using System.Windows.Forms;

namespace Bastion.EndToEnd.Fixture;

/// <summary>
/// The window of the test app that holds a file. Closing it, as Bastion's "Close app"
/// asks it to, releases the file and ends the program.
/// </summary>
public sealed class HoldWindow : Form
{
    public HoldWindow(string title, string file)
    {
        Text = title;
        ClientSize = new Size(520, 120);
        StartPosition = FormStartPosition.Manual;
        Location = new Point(40, 600);
        Controls.Add(new Label { Dock = DockStyle.Fill, Text = $"Holding {Path.GetFileName(file)} for the Bastion end-to-end tests.", TextAlign = ContentAlignment.MiddleCenter });
    }
}
