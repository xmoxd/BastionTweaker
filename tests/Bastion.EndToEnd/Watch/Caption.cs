using System.Drawing;
using System.Windows.Forms;

namespace Bastion.EndToEnd.Watch;

/// <summary>
/// A small strip at the top of the screen naming the step being tested, so anyone looking
/// at the test machine sees what is going on. It stays on top, never takes the focus and
/// lets clicks pass through to the window under it.
/// </summary>
public sealed class Caption : IDisposable
{
    #region Fields
    private readonly Thread thread;
    private readonly ManualResetEventSlim ready = new ManualResetEventSlim(false);
    private CaptionForm? form;
    #endregion

    private Caption()
    {
        thread = new Thread(RunForm) { IsBackground = true, Name = "Caption" };
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
        ready.Wait();
    }

    #region Public Methods
    public void Show(string text)
    {
        CaptionForm? shown = form;

        if (shown == null || shown.IsDisposed)
            return;

        shown.BeginInvoke(() => shown.SetText(text));
    }
    #endregion

    #region Private Methods
    private void RunForm()
    {
        form = new CaptionForm();
        form.Shown += (sender, args) => ready.Set();
        Application.Run(form);
    }
    #endregion

    #region Interface Implementations
    void IDisposable.Dispose()
    {
        CaptionForm? shown = form;

        if (shown != null && !shown.IsDisposed)
            shown.BeginInvoke(shown.Close);

        thread.Join(TimeSpan.FromSeconds(5));
        ready.Dispose();
    }
    #endregion

    #region Static Methods
    public static Caption Start()
    {
        return new Caption();
    }
    #endregion

    private sealed class CaptionForm : Form
    {
        #region Constants
        private const int ExtendedTopmost = 0x00000008;
        private const int ExtendedTransparent = 0x00000020;
        private const int ExtendedToolWindow = 0x00000080;
        private const int ExtendedLayered = 0x00080000;
        private const int ExtendedNoActivate = 0x08000000;
        private const int CaptionWidth = 1100;
        private const int CaptionHeight = 40;
        #endregion

        #region Fields
        private readonly Label label;
        #endregion

        #region Properties
        protected override bool ShowWithoutActivation
        {
            get
            {
                return true;
            }
        }

        protected override CreateParams CreateParams
        {
            get
            {
                CreateParams parameters = base.CreateParams;
                parameters.ExStyle |= ExtendedTopmost | ExtendedTransparent | ExtendedToolWindow | ExtendedLayered | ExtendedNoActivate;
                return parameters;
            }
        }
        #endregion

        public CaptionForm()
        {
            FormBorderStyle = FormBorderStyle.None;
            ShowInTaskbar = false;
            TopMost = true;
            StartPosition = FormStartPosition.Manual;
            BackColor = Color.FromArgb(32, 32, 32);
            Opacity = 0.88;
            Rectangle area = Screen.PrimaryScreen?.WorkingArea ?? new Rectangle(0, 0, 1920, 1080);
            int width = Math.Min(CaptionWidth, area.Width - 40);
            Bounds = new Rectangle(area.Left + ((area.Width - width) / 2), area.Top + 6, width, CaptionHeight);
            label = new Label
            {
                Dock = DockStyle.Fill,
                ForeColor = Color.White,
                Font = new Font("Segoe UI", 12f, FontStyle.Regular),
                TextAlign = ContentAlignment.MiddleCenter,
                AutoEllipsis = true,
                Text = "Bastion end-to-end tests",
            };
            Controls.Add(label);
        }

        #region Public Methods
        public void SetText(string text)
        {
            label.Text = text;
        }
        #endregion
    }
}
