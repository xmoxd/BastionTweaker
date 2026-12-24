using System.Drawing;
using System.Windows.Forms;

namespace Bastion.EndToEnd.Fixture;

/// <summary>
/// The test game: a borderless window that covers the whole primary monitor, as a
/// borderless full-screen game does, and keeps drawing so it looks alive.
/// </summary>
public sealed class GameWindow : Form
{
    #region Fields
    private readonly System.Windows.Forms.Timer frames = new System.Windows.Forms.Timer { Interval = 33 };
    private int frame;
    #endregion

    public GameWindow(string title)
    {
        Text = title;
        FormBorderStyle = FormBorderStyle.None;
        StartPosition = FormStartPosition.Manual;
        Bounds = Screen.PrimaryScreen!.Bounds;
        BackColor = Color.FromArgb(16, 24, 40);
        DoubleBuffered = true;
        frames.Tick += OnFrame;
        Shown += OnShown;
        FormClosed += (sender, e) => frames.Dispose();
    }

    #region Override Methods
    protected override void OnPaint(PaintEventArgs e)
    {
        base.OnPaint(e);
        using Brush brush = new SolidBrush(Color.FromArgb(80, 160, 255));
        int x = frame * 8 % Math.Max(1, ClientSize.Width);
        e.Graphics.FillRectangle(brush, x, ClientSize.Height / 2, 40, 40);
        TextRenderer.DrawText(e.Graphics, $"{Text}: test game for the Bastion end-to-end tests", Font, new Point(24, 24), Color.White);
    }
    #endregion

    #region Event Handlers
    private void OnShown(object? sender, EventArgs e)
    {
        Activate();
        frames.Start();
    }

    private void OnFrame(object? sender, EventArgs e)
    {
        frame++;
        Invalidate();
    }
    #endregion
}
