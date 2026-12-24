using Bastion.Presentation.Interfaces;
using Bastion.Vault.Enums;
using Bastion.Vault.Interfaces;
using Bastion.Windows.Secrets;
using Microsoft.UI;
using Microsoft.UI.Dispatching;
using Microsoft.UI.Text;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using Microsoft.UI.Xaml.Printing;
using Windows.Graphics.Printing;

namespace Bastion.App.Services;

/// <summary>
/// The vault's view of Windows and the main window: screen capture, crash dumps, the
/// idle time, the folders the exposed-secrets scan looks in, printing, and Windows
/// locking, sleeping or switching user.
/// </summary>
public sealed class VaultPlatformService : IVaultPlatform, IDisposable
{
    #region Constants
    private const double PrintMargin = 72;
    private const double PrintFontSize = 14;
    #endregion

    #region Fields
    private readonly Func<IReadOnlyList<string>> scanRoots;
    private readonly IHelloSigner helloSigner;
    private readonly bool protectsWindow;
    private readonly SessionEventsWatcher sessionEvents = new SessionEventsWatcher();
    private nint window;
    private DispatcherQueue? dispatcher;
    #endregion

    #region Events
    public event EventHandler<VaultLockReason>? LockNeeded;
    #endregion

    /// <param name="protectsWindow">False in sample data mode: the window can then be captured and the
    /// sample vault ignores how long the PC has been idle, so screenshots of it can be taken.</param>
    public VaultPlatformService(Func<IReadOnlyList<string>> scanRoots, IHelloSigner helloSigner, bool protectsWindow)
    {
        this.scanRoots = scanRoots;
        this.helloSigner = helloSigner;
        this.protectsWindow = protectsWindow;
    }

    #region Public Methods
    /// <summary>
    /// Connects to the main window once it exists and starts listening to Windows.
    /// </summary>
    public void Attach(Window shellWindow)
    {
        window = WinRT.Interop.WindowNative.GetWindowHandle(shellWindow);
        dispatcher = shellWindow.DispatcherQueue;
        sessionEvents.LockNeeded += OnSessionLockNeeded;
        sessionEvents.Start();
    }

    public void SetCaptureExcluded(bool excluded)
    {
        if (window != 0 && protectsWindow)
            WindowCapture.SetExcluded(window, excluded);
    }

    public void SetCrashDumpsExcluded(bool excluded)
    {
        CrashDumpGuard.SetExcluded(excluded);
    }

    public TimeSpan IdleTime()
    {
        if (!protectsWindow)
            return TimeSpan.Zero;

        return IdleClock.SinceLastInput();
    }

    public IReadOnlyList<string> ScanRoots()
    {
        return scanRoots();
    }

    public Task<bool> IsHelloAvailableAsync(CancellationToken cancellationToken)
    {
        return helloSigner.IsAvailableAsync(cancellationToken);
    }

    public async Task<bool> PrintAsync(string title, string text)
    {
        if (window == 0 || !PrintManager.IsSupported())
            return false;

        PrintDocument document = new PrintDocument();
        IPrintDocumentSource source = document.DocumentSource;
        FrameworkElement page = PrintedPage(text);
        TaskCompletionSource<bool> finished = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);

        document.Paginate += (sender, e) => document.SetPreviewPageCount(1, PreviewPageCountType.Final);
        document.GetPreviewPage += (sender, e) => document.SetPreviewPage(e.PageNumber, page);
        document.AddPages += (sender, e) =>
        {
            document.AddPage(page);
            document.AddPagesComplete();
        };

        PrintManager manager = PrintManagerInterop.GetForWindow(window);

        void OnPrintTaskRequested(PrintManager sender, PrintTaskRequestedEventArgs e)
        {
            PrintTask task = e.Request.CreatePrintTask(title, request => request.SetSource(source));
            task.Completed += (taskSender, completed) => finished.TrySetResult(completed.Completion == PrintTaskCompletion.Submitted);
        }

        manager.PrintTaskRequested += OnPrintTaskRequested;

        try
        {
            if (!await PrintManagerInterop.ShowPrintUIForWindowAsync(window))
                return false;

            return await finished.Task;
        }
        catch (Exception exception) when (exception is InvalidOperationException or System.Runtime.InteropServices.COMException)
        {
            return false;
        }
        finally
        {
            manager.PrintTaskRequested -= OnPrintTaskRequested;
        }
    }

    public void Dispose()
    {
        sessionEvents.LockNeeded -= OnSessionLockNeeded;
        sessionEvents.Dispose();
    }
    #endregion

    #region Event Handlers
    private void OnSessionLockNeeded(object? sender, VaultLockReason reason)
    {
        if (dispatcher == null)
            return;

        dispatcher.TryEnqueue(() => LockNeeded?.Invoke(this, reason));
    }
    #endregion

    #region Static Methods
    /// <summary>
    /// The printed page: black text on white whatever the app's theme, in a monospaced
    /// font so the key's letters and digits can't be mistaken for each other.
    /// </summary>
    private static Border PrintedPage(string text)
    {
        TextBlock block = new TextBlock
        {
            Text = text,
            TextWrapping = TextWrapping.Wrap,
            FontSize = PrintFontSize,
            FontFamily = new FontFamily("Consolas"),
            FontWeight = FontWeights.Normal,
            Foreground = new SolidColorBrush(Colors.Black)
        };

        return new Border
        {
            Background = new SolidColorBrush(Colors.White),
            Padding = new Thickness(PrintMargin),
            Child = block
        };
    }
    #endregion
}
