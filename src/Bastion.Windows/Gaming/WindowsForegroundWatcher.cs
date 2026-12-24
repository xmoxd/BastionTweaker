using Bastion.Core.Interfaces;
using Bastion.Core.Models;
using Windows.Win32;
using Windows.Win32.Foundation;
using Windows.Win32.Graphics.Gdi;
using Windows.Win32.UI.Accessibility;
using Windows.Win32.UI.WindowsAndMessaging;

namespace Bastion.Windows.Gaming;

/// <summary>
/// Follows the window in front with Windows' event hooks, in their out-of-process form only
/// (WINEVENT_OUTOFCONTEXT): Windows queues each event to this watcher's own thread, and
/// nothing of Bastion's is ever loaded into another program. The in-process form, which
/// would load a library into every program that raises an event, is never used.
///
/// The watcher sleeps in its message loop between events and polls nothing. While the window
/// in front belongs to a recognised game, a second hook, limited to that game's process,
/// reports its size changes, so a game that switches to full screen after it appears starts a
/// session.
/// </summary>
public sealed class WindowsForegroundWatcher : IForegroundWatcher
{
    #region Constants
    /// <summary>
    /// The only flags the watcher hooks with: out of process, skipping Bastion's own windows.
    /// </summary>
    public const uint HookFlags = PInvoke.WINEVENT_OUTOFCONTEXT | PInvoke.WINEVENT_SKIPOWNPROCESS;
    private const int WindowObject = 0;
    private const int SelfChild = 0;
    #endregion

    #region Fields
    private readonly WINEVENTPROC foregroundCallback;
    private readonly WINEVENTPROC locationCallback;
    private readonly ManualResetEventSlim started = new ManualResetEventSlim();
    private Thread? thread;
    private uint threadId;
    private Func<int, bool> followSize = processId => false;
    private HWINEVENTHOOK locationHook;
    private bool lastCovered;
    #endregion

    #region Events
    public event EventHandler<ForegroundWindow>? Changed;
    #endregion

    public WindowsForegroundWatcher()
    {
        foregroundCallback = OnForegroundEvent;
        locationCallback = OnLocationEvent;
    }

    #region Public Methods
    public void StartWatching(Func<int, bool> followSize)
    {
        if (thread != null)
            return;

        this.followSize = followSize;
        started.Reset();
        thread = new Thread(Run) { IsBackground = true, Name = "Bastion foreground watcher" };
        thread.Start();
        started.Wait();
    }

    public void StopWatching()
    {
        Thread? running = thread;
        if (running == null)
            return;

        PInvoke.PostThreadMessage(threadId, PInvoke.WM_QUIT, default, default);
        running.Join();
        thread = null;
    }

    public void Dispose()
    {
        StopWatching();
        started.Dispose();
    }
    #endregion

    #region Private Methods
    private void Run()
    {
        threadId = PInvoke.GetCurrentThreadId();
        HWINEVENTHOOK foregroundHook = PInvoke.SetWinEventHook(PInvoke.EVENT_SYSTEM_FOREGROUND, PInvoke.EVENT_SYSTEM_FOREGROUND, HINSTANCE.Null, foregroundCallback, 0, 0, HookFlags);
        // Make sure the thread has a message queue before anyone posts to it.
        PInvoke.PeekMessage(out MSG _, HWND.Null, 0, 0, PEEK_MESSAGE_REMOVE_TYPE.PM_NOREMOVE);
        started.Set();
        Report(PInvoke.GetForegroundWindow());

        while (PInvoke.GetMessage(out MSG message, HWND.Null, 0, 0).Value > 0)
        {
            PInvoke.TranslateMessage(message);
            PInvoke.DispatchMessage(message);
        }

        UnhookLocation();
        if (!foregroundHook.IsNull)
            PInvoke.UnhookWinEvent(foregroundHook);
    }

    private void OnForegroundEvent(HWINEVENTHOOK hook, uint eventType, HWND window, int objectId, int childId, uint eventThread, uint eventTime)
    {
        Report(window);
    }

    private void OnLocationEvent(HWINEVENTHOOK hook, uint eventType, HWND window, int objectId, int childId, uint eventThread, uint eventTime)
    {
        if (objectId != WindowObject || childId != SelfChild || window != PInvoke.GetForegroundWindow())
            return;

        bool covers = CoversMonitor(window);
        if (covers == lastCovered)
            return;

        lastCovered = covers;
        Raise(window, covers);
    }

    private unsafe void Report(HWND window)
    {
        if (window.IsNull)
            return;

        uint processId;
        if (PInvoke.GetWindowThreadProcessId(window, &processId) == 0)
            return;

        UnhookLocation();
        if (SafeFollow((int)processId))
            locationHook = PInvoke.SetWinEventHook(PInvoke.EVENT_OBJECT_LOCATIONCHANGE, PInvoke.EVENT_OBJECT_LOCATIONCHANGE, HINSTANCE.Null, locationCallback, processId, 0, HookFlags);

        lastCovered = CoversMonitor(window);
        Raise(window, lastCovered);
    }

    private bool SafeFollow(int processId)
    {
        try
        {
            return followSize(processId);
        }
        catch (InvalidOperationException)
        {
            return false;
        }
    }

    private unsafe void Raise(HWND window, bool covers)
    {
        uint processId;
        if (PInvoke.GetWindowThreadProcessId(window, &processId) == 0)
            return;

        Changed?.Invoke(this, new ForegroundWindow { Handle = (nint)window.Value, ProcessId = (int)processId, CoversMonitor = covers });
    }

    private void UnhookLocation()
    {
        if (locationHook.IsNull)
            return;

        PInvoke.UnhookWinEvent(locationHook);
        locationHook = default;
    }
    #endregion

    #region Static Methods
    /// <summary>
    /// True when the window covers its whole monitor, as a full-screen or borderless game does.
    /// </summary>
    private static unsafe bool CoversMonitor(HWND window)
    {
        if (!PInvoke.GetWindowRect(window, out RECT bounds))
            return false;

        HMONITOR monitor = PInvoke.MonitorFromWindow(window, MONITOR_FROM_FLAGS.MONITOR_DEFAULTTONEAREST);
        MONITORINFO information = new MONITORINFO { cbSize = (uint)sizeof(MONITORINFO) };
        if (monitor.IsNull || !PInvoke.GetMonitorInfo(monitor, ref information))
            return false;

        RECT screen = information.rcMonitor;
        return bounds.left <= screen.left && bounds.top <= screen.top && bounds.right >= screen.right && bounds.bottom >= screen.bottom;
    }
    #endregion
}
