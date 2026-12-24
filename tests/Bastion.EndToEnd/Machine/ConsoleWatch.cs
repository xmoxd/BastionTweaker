using System.Diagnostics;

namespace Bastion.EndToEnd.Machine;

/// <summary>
/// Watches the desktop for a console window while Bastion works in the background. Every
/// 50 ms it lists the top-level windows and records any visible console host or Windows
/// Terminal window that was not there when the watch began, however briefly it stays.
/// </summary>
public sealed class ConsoleWatch : IDisposable
{
    #region Constants
    private const int PollMilliseconds = 50;
    #endregion

    #region Static Fields
    private static readonly string[] consoleClasses = ["ConsoleWindowClass", "CASCADIA_HOSTING_WINDOW_CLASS", "PseudoConsoleWindow"];
    #endregion

    #region Fields
    private readonly HashSet<IntPtr> before;
    private readonly List<string> seen = [];
    private readonly Lock gate = new Lock();
    private readonly CancellationTokenSource stop = new CancellationTokenSource();
    private readonly Thread thread;
    #endregion

    public ConsoleWatch()
    {
        before = [.. ConsoleWindows().Select(window => window.Handle)];
        thread = new Thread(Watch) { IsBackground = true, Name = "Console watch" };
        thread.Start();
    }

    #region Public Methods
    /// <summary>
    /// The windows that appeared, as "class (process)", in the order they were first seen.
    /// </summary>
    public IReadOnlyList<string> Seen()
    {
        lock (gate)
        {
            return [.. seen];
        }
    }

    public void Dispose()
    {
        stop.Cancel();
        thread.Join();
        stop.Dispose();
    }
    #endregion

    #region Private Methods
    private void Watch()
    {
        HashSet<IntPtr> recorded = [];

        while (!stop.IsCancellationRequested)
        {
            foreach ((IntPtr handle, string description) in ConsoleWindows())
            {
                if (before.Contains(handle) || !recorded.Add(handle))
                    continue;

                lock (gate)
                {
                    seen.Add(description);
                }
            }

            stop.Token.WaitHandle.WaitOne(PollMilliseconds);
        }
    }
    #endregion

    #region Static Methods
    private static List<(IntPtr Handle, string Description)> ConsoleWindows()
    {
        List<(IntPtr, string)> windows = [];
        char[] name = new char[256];

        NativeMethods.EnumWindows((window, parameter) =>
        {
            int length = NativeMethods.GetClassNameW(window, name, name.Length);
            string className = new string(name, 0, Math.Max(length, 0));

            if (consoleClasses.Contains(className, StringComparer.Ordinal) && NativeMethods.IsWindowVisible(window))
            {
                string owner = NativeMethods.GetWindowThreadProcessId(window, out uint processId) == 0 ? "unknown" : ProcessName(processId);
                windows.Add((window, $"{className} ({owner})"));
            }

            return true;
        }, IntPtr.Zero);

        return windows;
    }

    private static string ProcessName(uint processId)
    {
        try
        {
            using Process process = Process.GetProcessById((int)processId);
            return process.ProcessName;
        }
        catch (ArgumentException)
        {
            return processId.ToString(System.Globalization.CultureInfo.InvariantCulture);
        }
        catch (InvalidOperationException)
        {
            return processId.ToString(System.Globalization.CultureInfo.InvariantCulture);
        }
    }
    #endregion
}
