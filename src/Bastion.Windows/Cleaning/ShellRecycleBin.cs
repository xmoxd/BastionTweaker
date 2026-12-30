using Bastion.Core.Interfaces;
using Bastion.Core.Models;
using Windows.Win32;
using Windows.Win32.Foundation;
using Windows.Win32.UI.Shell;

namespace Bastion.Windows.Cleaning;

/// <summary>
/// The Recycle Bin through the shell: SHQueryRecycleBin for its size and SHEmptyRecycleBin,
/// without confirmation, progress window or sound, to empty it, on every drive.
/// </summary>
public sealed unsafe class ShellRecycleBin : IRecycleBin
{
    #region Constants
    private const uint NoConfirmation = 0x00000001;
    private const uint NoProgressUi = 0x00000002;
    private const uint NoSound = 0x00000004;
    private const int AlreadyEmpty = unchecked((int)0x8000FFFF);
    #endregion

    #region Public Methods
    public RecycleBinUsage? Query()
    {
        SHQUERYRBINFO information = new SHQUERYRBINFO { cbSize = (uint)sizeof(SHQUERYRBINFO) };
        HRESULT result = PInvoke.SHQueryRecycleBin(null, ref information);

        if (result.Failed)
            return null;

        return new RecycleBinUsage { Size = information.i64Size, ItemCount = information.i64NumItems };
    }

    public void Empty()
    {
        HRESULT result = PInvoke.SHEmptyRecycleBin(HWND.Null, null, NoConfirmation | NoProgressUi | NoSound);

        // Windows answers E_UNEXPECTED when there was nothing to empty.
        if (result.Failed && result.Value != AlreadyEmpty)
            throw new InvalidOperationException($"Windows could not empty the Recycle Bin (0x{result.Value:X8}).");
    }
    #endregion
}
