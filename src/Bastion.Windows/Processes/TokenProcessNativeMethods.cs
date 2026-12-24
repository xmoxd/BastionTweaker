using System.Runtime.InteropServices;

namespace Bastion.Windows.Processes;

/// <summary>
/// CreateProcessWithTokenW, which CsWin32 does not generate. The structures are the
/// CsWin32 STARTUPINFOW and PROCESS_INFORMATION, passed by pointer.
/// </summary>
internal static partial class TokenProcessNativeMethods
{
    #region Constants
    internal const uint CreateSuspended = 0x00000004;
    internal const uint CreateNewConsole = 0x00000010;
    internal const uint CreateUnicodeEnvironment = 0x00000400;
    #endregion

    #region Static Methods
    [LibraryImport("advapi32.dll", SetLastError = true)]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    internal static unsafe partial int CreateProcessWithTokenW(nint token, uint logonFlags, char* applicationName, char* commandLine, uint creationFlags, void* environment, char* currentDirectory, void* startupInfo, void* processInformation);
    #endregion
}
