using System.Runtime.InteropServices;

namespace Bastion.Windows.Hosting;

/// <summary>
/// Lets the copy of Bastion already running bring its window forward when a second copy
/// hands it the launch: Windows lets only the program in front give that right away.
/// </summary>
public static partial class ForegroundRights
{
    #region Static Methods
    public static bool Allow(uint processId)
    {
        return AllowSetForegroundWindow(processId);
    }

    [LibraryImport("user32.dll")]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool AllowSetForegroundWindow(uint processId);
    #endregion
}
