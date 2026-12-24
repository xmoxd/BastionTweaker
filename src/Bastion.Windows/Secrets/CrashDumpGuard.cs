using Windows.Win32;

namespace Bastion.Windows.Secrets;

/// <summary>
/// Keeps Bastion's memory out of Windows Error Reporting while the vault is unlocked: the
/// app is excluded from crash reports, and any report made anyway leaves the memory heap
/// out. A person with administrator rights can still read a running program's memory;
/// SECURITY.md says so.
/// </summary>
public static class CrashDumpGuard
{
    #region Constants
    private const uint NoHeapFlag = 0x00000001;
    #endregion

    #region Static Fields
    private static readonly Lock gate = new Lock();
    private static bool excluded;
    #endregion

    #region Static Methods
    public static void SetExcluded(bool exclude)
    {
        lock (gate)
        {
            if (exclude == excluded)
                return;

            string? path = Environment.ProcessPath;

            if (path == null)
                return;

            if (exclude)
            {
                PInvoke.WerSetFlags((global::Windows.Win32.System.ErrorReporting.WER_FAULT_REPORTING)NoHeapFlag);
                excluded = PInvoke.WerAddExcludedApplication(path, false).Succeeded;
            }
            else
            {
                PInvoke.WerRemoveExcludedApplication(path, false);
                excluded = false;
            }
        }
    }
    #endregion
}
