using System.Runtime.InteropServices;
using Bastion.Windows.Storage;
using Microsoft.Win32.SafeHandles;
using Windows.Win32;
using Windows.Win32.Foundation;
using Windows.Win32.Storage.FileSystem;
using Windows.Win32.UI.Shell;

namespace Bastion.Windows.Unlock;

/// <summary>
/// The helper side of "Move to Recycle Bin", run as "Bastion.Agent --recycle path" with the
/// signed-in user's own rights (never elevated), so the item goes to that user's Recycle Bin
/// and a path swapped for a link can't borrow administrator rights.
///
/// The move is done by the Windows shell, as Explorer does it. When the shell is about to
/// delete the item permanently instead (no Recycle Bin on the drive, or the item is too
/// large for it), the operation is cancelled before anything is deleted. The shell moves a
/// link itself, never what it points to. No window or question is shown.
/// </summary>
public static class RecycleBinMove
{
    #region Constants
    public const string Switch = "--recycle";
    public const int ExitMoved = 0;
    public const int ExitFailed = 1;
    public const int ExitUsage = 2;
    public const int ExitNoRecycleBin = 3;
    public const int ExitNoRights = 4;

    /// <summary>
    /// TSF_DELETE_RECYCLE_IF_POSSIBLE: set when the shell will recycle the item, clear when it
    /// would delete it for good.
    /// </summary>
    private const uint RecycleIfPossible = 0x00000080;
    private const int AccessDenied = unchecked((int)0x80070005);
    private const int Aborted = unchecked((int)0x80004004);
    private const int Cancelled = unchecked((int)0x800704C7);
    private const int RequiresElevation = unchecked((int)0x80270002);
    private const int SourceAccessDenied = unchecked((int)0x80270021);
    private const int ErrorAccessDenied = 5;
    private const uint DeleteAccess = 0x00010000;
    #endregion

    #region Static Methods
    /// <summary>
    /// Moves the path named by the one argument after <see cref="Switch"/>; returns the exit code.
    /// </summary>
    public static int Run(IReadOnlyList<string> arguments)
    {
        if (arguments.Count != 1 || !Path.IsPathFullyQualified(arguments[0]))
            return ExitUsage;

        int result = ExitFailed;
        Thread thread = new Thread(() => result = Move(arguments[0]));

        // The shell's file operations expect a single-threaded apartment.
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
        thread.Join();
        return result;
    }

    private static unsafe int Move(string path)
    {
        HRESULT created = PInvoke.SHCreateItemFromParsingName(path, null, out IShellItem item);

        if (created.Failed)
            return created.Value == AccessDenied ? ExitNoRights : ExitFailed;

        IFileOperation operation = (IFileOperation)new FileOperation();
        RecycleSink sink = new RecycleSink();

        try
        {
            operation.SetOperationFlags(FILEOPERATION_FLAGS.FOF_ALLOWUNDO | FILEOPERATION_FLAGS.FOFX_RECYCLEONDELETE | FILEOPERATION_FLAGS.FOF_NOCONFIRMATION | FILEOPERATION_FLAGS.FOF_SILENT | FILEOPERATION_FLAGS.FOF_NOERRORUI | FILEOPERATION_FLAGS.FOF_NOCONFIRMMKDIR | FILEOPERATION_FLAGS.FOFX_EARLYFAILURE);
            operation.DeleteItem(item, sink);
            operation.PerformOperations();
        }
        catch (COMException exception)
        {
            if (sink.WouldDeletePermanently)
                return ExitNoRecycleBin;

            return ExitForFailure(exception.HResult, UserMayDelete(path));
        }
        finally
        {
            Marshal.ReleaseComObject(operation);
            Marshal.ReleaseComObject(item);
        }

        if (sink.WouldDeletePermanently)
            return ExitNoRecycleBin;

        if (sink.DeleteResult != null && sink.DeleteResult.Value >= 0)
            return ExitMoved;

        return ExitForFailure(sink.DeleteResult, UserMayDelete(path));
    }

    /// <summary>
    /// Why a move failed. The shell reports missing rights in more than one way: plain
    /// "access denied", or its own "access denied on the source" and "needs elevation". When
    /// it says something else, the user's own right to delete the file decides, so a file only
    /// administrators may change always offers the permanent delete.
    /// </summary>
    public static int ExitForFailure(int? result, bool userMayDelete)
    {
        if (result is AccessDenied or SourceAccessDenied or RequiresElevation)
            return ExitNoRights;

        return userMayDelete ? ExitFailed : ExitNoRights;
    }

    /// <summary>
    /// Whether this account, with its own rights, may delete the path: only an "access denied"
    /// answer says no, since a file in use or gone is a different failure.
    /// </summary>
    private static bool UserMayDelete(string path)
    {
        using SafeFileHandle handle = PInvoke.CreateFile(NativeDirectoryReader.ToExtendedPath(path), DeleteAccess, FILE_SHARE_MODE.FILE_SHARE_READ | FILE_SHARE_MODE.FILE_SHARE_WRITE | FILE_SHARE_MODE.FILE_SHARE_DELETE, null, FILE_CREATION_DISPOSITION.OPEN_EXISTING, FILE_FLAGS_AND_ATTRIBUTES.FILE_FLAG_BACKUP_SEMANTICS | FILE_FLAGS_AND_ATTRIBUTES.FILE_FLAG_OPEN_REPARSE_POINT, null);
        return !handle.IsInvalid || Marshal.GetLastWin32Error() != ErrorAccessDenied;
    }
    #endregion

    /// <summary>
    /// Watches the one delete: cancels it when the shell would not recycle, and keeps the
    /// result. Every other notification is ignored.
    /// </summary>
    private sealed class RecycleSink : IFileOperationProgressSink
    {
        #region Properties
        public bool WouldDeletePermanently { get; private set; }

        public int? DeleteResult { get; private set; }
        #endregion

        #region Interface Implementations
        public void PreDeleteItem(uint dwFlags, IShellItem psiItem)
        {
            if ((dwFlags & RecycleIfPossible) != 0)
                return;

            WouldDeletePermanently = true;
            Marshal.ThrowExceptionForHR(Aborted);
        }

        public void PostDeleteItem(uint dwFlags, IShellItem psiItem, HRESULT hrDelete, IShellItem psiNewlyCreated)
        {
            DeleteResult = hrDelete.Value == Cancelled ? Aborted : hrDelete.Value;
        }

        public void StartOperations()
        {
        }

        public void FinishOperations(HRESULT hrResult)
        {
        }

        public void PreRenameItem(uint dwFlags, IShellItem psiItem, PCWSTR pszNewName)
        {
        }

        public void PostRenameItem(uint dwFlags, IShellItem psiItem, PCWSTR pszNewName, HRESULT hrRename, IShellItem psiNewlyCreated)
        {
        }

        public void PreMoveItem(uint dwFlags, IShellItem psiItem, IShellItem psiDestinationFolder, PCWSTR pszNewName)
        {
        }

        public void PostMoveItem(uint dwFlags, IShellItem psiItem, IShellItem psiDestinationFolder, PCWSTR pszNewName, HRESULT hrMove, IShellItem psiNewlyCreated)
        {
        }

        public void PreCopyItem(uint dwFlags, IShellItem psiItem, IShellItem psiDestinationFolder, PCWSTR pszNewName)
        {
        }

        public void PostCopyItem(uint dwFlags, IShellItem psiItem, IShellItem psiDestinationFolder, PCWSTR pszNewName, HRESULT hrCopy, IShellItem psiNewlyCreated)
        {
        }

        public void PreNewItem(uint dwFlags, IShellItem psiDestinationFolder, PCWSTR pszNewName)
        {
        }

        public void PostNewItem(uint dwFlags, IShellItem psiDestinationFolder, PCWSTR pszNewName, PCWSTR pszTemplateName, uint dwFileAttributes, HRESULT hrNew, IShellItem psiNewItem)
        {
        }

        public void UpdateProgress(uint iWorkTotal, uint iWorkSoFar)
        {
        }

        public void ResetTimer()
        {
        }

        public void PauseTimer()
        {
        }

        public void ResumeTimer()
        {
        }
        #endregion
    }
}
