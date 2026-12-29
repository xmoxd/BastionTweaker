using System.Runtime.InteropServices;
using static Bastion.Windows.Hosting.NotifyIconNativeMethods;

namespace Bastion.Windows.Hosting;

/// <summary>
/// Bastion's icon in the notification area, by the clock. Clicking it, or choosing it with
/// the keyboard, raises <see cref="Opened"/>; right-clicking it shows the menu the owner
/// gives when asked, and the line chosen is passed to the owner by its id.
///
/// It lives on a hidden window of the thread that makes it, which must be the UI thread:
/// that thread's message loop delivers the icon's messages. When Explorer restarts, the
/// icon is added again.
/// </summary>
public sealed class NotifyIcon : IDisposable
{
    #region Constants
    private const string ClassName = "BastionTweaker.NotifyIcon";
    private const string TaskbarCreatedMessage = "TaskbarCreated";
    private const uint IconId = 1;
    private const uint CallbackMessage = MessageApp + 1;
    private const int MaxTipLength = 127;
    #endregion

    #region Fields
    private readonly WindowProcedureCallback procedure;
    private readonly Func<IReadOnlyList<TrayMenuItem>> menu;
    private readonly Action<int> chosen;
    private readonly nint instance;
    private readonly nint className;
    private readonly nint window;
    private readonly nint icon;
    private readonly uint taskbarCreated;
    private string tip;
    private bool isAdded;
    private bool isDisposed;
    #endregion

    #region Events
    public event EventHandler? Opened;
    #endregion

    private NotifyIcon(string iconPath, string tip, Func<IReadOnlyList<TrayMenuItem>> menu, Action<int> chosen)
    {
        this.tip = tip;
        this.menu = menu;
        this.chosen = chosen;
        procedure = OnWindowMessage;
        instance = GetModuleHandle(null);
        className = Marshal.StringToHGlobalUni(ClassName);
        taskbarCreated = RegisterWindowMessage(TaskbarCreatedMessage);
        WindowClass windowClass = new WindowClass { Size = (uint)Marshal.SizeOf<WindowClass>(), WindowProcedure = Marshal.GetFunctionPointerForDelegate(procedure), Instance = instance, ClassName = className };

        if (RegisterClassEx(windowClass) == 0)
        {
            Marshal.FreeHGlobal(className);
            throw new InvalidOperationException($"The notification area icon could not be made: error {Marshal.GetLastPInvokeError()}.");
        }

        window = CreateWindowEx(0, ClassName, tip, WindowStylePopup, 0, 0, 0, 0, 0, 0, instance, 0);

        if (window == 0)
        {
            int error = Marshal.GetLastPInvokeError();
            UnregisterClass(ClassName, instance);
            Marshal.FreeHGlobal(className);
            throw new InvalidOperationException($"The notification area icon could not be made: error {error}.");
        }

        icon = LoadImage(0, iconPath, ImageIcon, GetSystemMetrics(SmallIconWidth), GetSystemMetrics(SmallIconHeight), LoadFromFile);
    }

    #region Public Methods
    /// <summary>
    /// Adds the icon. False when Windows refuses it, as it can while Explorer is starting;
    /// it is added again when Explorer is ready.
    /// </summary>
    public bool Show()
    {
        NotifyIconData data = Describe();
        isAdded = ShellNotifyIcon(AddIcon, data);

        if (isAdded)
        {
            data.TimeoutOrVersion = IconVersion4;
            ShellNotifyIcon(SetVersion, data);
        }

        return isAdded;
    }

    /// <summary>
    /// The text shown when the pointer rests on the icon.
    /// </summary>
    public void SetTip(string text)
    {
        tip = text;

        if (isAdded)
            ShellNotifyIcon(ModifyIcon, Describe());
    }
    #endregion

    #region Private Methods
    private unsafe NotifyIconData Describe()
    {
        NotifyIconData data = new NotifyIconData { Size = (uint)sizeof(NotifyIconData), Window = window, Id = IconId, Flags = FlagMessage | FlagIcon | FlagTip | FlagShowTip, CallbackMessage = CallbackMessage, Icon = icon };
        string text = tip.Length > MaxTipLength ? tip[..MaxTipLength] : tip;

        for (int i = 0; i < text.Length; i++)
            data.Tip[i] = text[i];

        return data;
    }

    /// <summary>
    /// Shows the menu at the point Windows gives, in screen pixels. The window is brought
    /// forward first and nudged afterwards, as Windows asks, so the menu closes when the
    /// person clicks elsewhere.
    /// </summary>
    private void ShowMenu(int x, int y)
    {
        nint popup = CreatePopupMenu();

        if (popup == 0)
            return;

        try
        {
            foreach (TrayMenuItem item in menu())
            {
                if (item.IsSeparator)
                {
                    AppendMenu(popup, MenuSeparator, 0, null);
                    continue;
                }

                AppendMenu(popup, MenuString | (item.IsEnabled ? 0 : MenuGrayed), (nuint)item.Id, item.Text);

                if (item.IsDefault)
                    SetMenuDefaultItem(popup, (uint)item.Id, 0);
            }

            SetForegroundWindow(window);
            int id = TrackPopupMenuEx(popup, TrackReturnCommand | TrackRightButton | TrackRightAlign | TrackBottomAlign, x, y, window, 0);
            PostMessage(window, MessageNull, 0, 0);

            if (id != 0)
                chosen(id);
        }
        finally
        {
            DestroyMenu(popup);
        }
    }

    /// <summary>
    /// With version 4 the low word of lParam is the event and wParam holds the point.
    /// Nothing may escape into Windows' message loop, so a failure in a handler is dropped
    /// here after the owner's own handling.
    /// </summary>
    private nint OnWindowMessage(nint hwnd, uint message, nint wParam, nint lParam)
    {
        if (message == taskbarCreated && taskbarCreated != 0)
        {
            Show();
            return 0;
        }

        if (message != CallbackMessage)
            return DefWindowProc(hwnd, message, wParam, lParam);

        uint notification = (uint)(lParam & 0xFFFF);

        try
        {
            if (notification is NotifySelect or NotifyKeySelect)
                Opened?.Invoke(this, EventArgs.Empty);
            else if (notification == MessageContextMenu)
                ShowMenu((short)(wParam & 0xFFFF), (short)((wParam >> 16) & 0xFFFF));
        }
        catch (Exception exception) when (exception is InvalidOperationException or COMException or IOException or UnauthorizedAccessException)
        {
        }

        return 0;
    }
    #endregion

    #region Interface Implementations
    void IDisposable.Dispose()
    {
        if (isDisposed)
            return;

        isDisposed = true;

        if (isAdded)
            ShellNotifyIcon(DeleteIcon, Describe());

        isAdded = false;
        DestroyWindow(window);
        UnregisterClass(ClassName, instance);
        Marshal.FreeHGlobal(className);

        if (icon != 0)
            DestroyIcon(icon);
    }
    #endregion

    #region Static Methods
    /// <summary>
    /// Makes the icon's hidden window on this thread; <see cref="Show"/> then adds the icon.
    /// Throws <see cref="InvalidOperationException"/> when Windows refuses the window.
    /// </summary>
    public static NotifyIcon Create(string iconPath, string tip, Func<IReadOnlyList<TrayMenuItem>> menu, Action<int> chosen)
    {
        return new NotifyIcon(iconPath, tip, menu, chosen);
    }
    #endregion

    private delegate nint WindowProcedureCallback(nint window, uint message, nint wParam, nint lParam);
}
