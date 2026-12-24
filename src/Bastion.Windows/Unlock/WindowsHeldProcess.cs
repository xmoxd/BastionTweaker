using System.Runtime.InteropServices;
using Bastion.Core.Enums;
using Bastion.Core.Interfaces;
using Microsoft.Win32.SafeHandles;
using Windows.Win32;
using Windows.Win32.Foundation;
using Windows.Win32.System.Threading;
using Windows.Win32.UI.WindowsAndMessaging;

namespace Bastion.Windows.Unlock;

/// <summary>
/// A holder opened when it was listed. While the handle is open Windows cannot reuse the
/// process number, so the windows Close app writes to and the process End process ends are
/// the ones that were shown. Before either, the image path and start time are read again
/// through the handle and must match what was listed.
/// </summary>
internal sealed class WindowsHeldProcess : IHeldProcess
{
    #region Constants
    private const int ImagePathLength = 32 * 1024;
    private const uint StillActive = 0x00000102;
    private const uint ExitCode = 1;
    #endregion

    #region Fields
    private readonly SafeFileHandle? handle;
    private readonly long startFileTime;
    #endregion

    #region Properties
    public int ProcessId { get; }

    public string Name { get; }

    public string? ImagePath { get; }

    public DateTimeOffset StartTime { get; }

    public HolderKind Kind { get; }

    public string? ServiceName { get; }

    public bool IsCritical { get; }

    public bool CanAct
    {
        get
        {
            return handle != null;
        }
    }
    #endregion

    private WindowsHeldProcess(SafeFileHandle? handle, int processId, string name, string? imagePath, long startFileTime, HolderKind kind, string? serviceName, bool isCritical)
    {
        this.handle = handle;
        this.startFileTime = startFileTime;
        ProcessId = processId;
        Name = name;
        ImagePath = imagePath;
        StartTime = startFileTime > 0 ? DateTimeOffset.FromFileTime(startFileTime) : DateTimeOffset.MinValue;
        Kind = kind;
        ServiceName = serviceName;
        IsCritical = isCritical;
    }

    #region Public Methods
    public bool IsSameProcess()
    {
        if (handle == null || handle.IsClosed)
            return false;

        if (PInvoke.WaitForSingleObject(handle, 0) != (WAIT_EVENT)StillActive)
            return false;

        return string.Equals(ReadImagePath(handle), ImagePath, StringComparison.OrdinalIgnoreCase) && ReadStartTime(handle) == startFileTime;
    }

    public bool RequestClose()
    {
        if (handle == null)
            return false;

        List<HWND> windows = FindTopLevelWindows(ProcessId);

        foreach (HWND window in windows)
            PInvoke.PostMessage(window, PInvoke.WM_CLOSE, default, default);

        return windows.Count > 0;
    }

    public async Task<bool> WaitForExitAsync(TimeSpan timeout, CancellationToken cancellationToken)
    {
        if (handle == null)
            return false;

        DateTime deadline = DateTime.UtcNow + timeout;

        while (DateTime.UtcNow < deadline)
        {
            if (PInvoke.WaitForSingleObject(handle, 0) == WAIT_EVENT.WAIT_OBJECT_0)
                return true;

            await Task.Delay(100, cancellationToken);
        }

        return PInvoke.WaitForSingleObject(handle, 0) == WAIT_EVENT.WAIT_OBJECT_0;
    }

    public void Terminate()
    {
        if (handle == null || !PInvoke.TerminateProcess(handle, ExitCode))
            throw new InvalidOperationException($"{Name} could not be ended: {Marshal.GetLastPInvokeErrorMessage()}");
    }

    public void Dispose()
    {
        handle?.Dispose();
    }
    #endregion

    #region Static Methods
    /// <summary>
    /// Opens the process and reads what is shown about it. A process Bastion may not open is
    /// still listed, without actions. A process whose start time differs from the one the
    /// Restart Manager reported has already been replaced and is left out.
    /// </summary>
    internal static WindowsHeldProcess? Open(int processId, long? expectedStartTime, string? name, string? serviceName, bool isCritical)
    {
        const PROCESS_ACCESS_RIGHTS actAccess = PROCESS_ACCESS_RIGHTS.PROCESS_QUERY_LIMITED_INFORMATION | PROCESS_ACCESS_RIGHTS.PROCESS_TERMINATE | PROCESS_ACCESS_RIGHTS.PROCESS_SYNCHRONIZE;
        SafeFileHandle opened = PInvoke.OpenProcess_SafeHandle(actAccess, false, (uint)processId);
        SafeFileHandle? queryOnly = null;

        if (opened.IsInvalid)
        {
            opened.Dispose();
            queryOnly = PInvoke.OpenProcess_SafeHandle(PROCESS_ACCESS_RIGHTS.PROCESS_QUERY_LIMITED_INFORMATION, false, (uint)processId);

            if (queryOnly.IsInvalid)
            {
                queryOnly.Dispose();
                return name == null ? null : new WindowsHeldProcess(null, processId, name, null, 0, serviceName == null ? HolderKind.BackgroundProcess : HolderKind.Service, serviceName, isCritical);
            }
        }

        SafeFileHandle reader = queryOnly ?? opened;
        string? imagePath = ReadImagePath(reader);
        long startTime = ReadStartTime(reader);

        if (expectedStartTime != null && expectedStartTime.Value != 0 && expectedStartTime.Value != startTime)
        {
            reader.Dispose();
            return null;
        }

        bool critical = isCritical || IsCriticalProcess(reader);
        HolderKind kind = serviceName != null ? HolderKind.Service : FindTopLevelWindows(processId).Count > 0 ? HolderKind.App : HolderKind.BackgroundProcess;
        string shownName = !string.IsNullOrWhiteSpace(name) ? name : DescribeImage(imagePath) ?? $"Process {processId}";

        // Only a fully opened process can be acted on; a query-only one is shown as it is.
        if (queryOnly != null)
        {
            queryOnly.Dispose();
            return new WindowsHeldProcess(null, processId, shownName, imagePath, startTime, kind, serviceName, critical);
        }

        return new WindowsHeldProcess(opened, processId, shownName, imagePath, startTime, kind, serviceName, critical);
    }

    private static string? DescribeImage(string? imagePath)
    {
        if (imagePath == null)
            return null;

        try
        {
            string? description = System.Diagnostics.FileVersionInfo.GetVersionInfo(imagePath).FileDescription;
            return string.IsNullOrWhiteSpace(description) ? Path.GetFileNameWithoutExtension(imagePath) : description.Trim();
        }
        catch (FileNotFoundException)
        {
            return Path.GetFileNameWithoutExtension(imagePath);
        }
    }

    private static string? ReadImagePath(SafeFileHandle process)
    {
        char[] buffer = new char[ImagePathLength];
        uint length = ImagePathLength;

        if (!PInvoke.QueryFullProcessImageName(process, PROCESS_NAME_FORMAT.PROCESS_NAME_WIN32, buffer, ref length))
            return null;

        return new string(buffer, 0, (int)length);
    }

    internal static long ReadStartTime(SafeFileHandle process)
    {
        if (!PInvoke.GetProcessTimes(process, out global::System.Runtime.InteropServices.ComTypes.FILETIME creation, out _, out _, out _))
            return 0;

        return (long)(((ulong)(uint)creation.dwHighDateTime << 32) | (uint)creation.dwLowDateTime);
    }

    private static bool IsCriticalProcess(SafeFileHandle process)
    {
        return PInvoke.IsProcessCritical(process, out BOOL critical) && critical;
    }

    /// <summary>
    /// The process's visible top-level windows that no other window owns: the ones the
    /// taskbar shows and the close button closes.
    /// </summary>
    private static unsafe List<HWND> FindTopLevelWindows(int processId)
    {
        List<HWND> windows = [];

        PInvoke.EnumWindows((window, _) =>
        {
            uint owner;

            if (PInvoke.GetWindowThreadProcessId(window, &owner) != 0 && owner == processId && PInvoke.IsWindowVisible(window) && PInvoke.GetWindow(window, GET_WINDOW_CMD.GW_OWNER).IsNull)
                windows.Add(window);

            return true;
        }, default);

        return windows;
    }
    #endregion
}
