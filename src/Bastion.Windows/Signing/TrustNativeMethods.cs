using System.Runtime.InteropServices;

namespace Bastion.Windows.Signing;

/// <summary>
/// WinVerifyTrust and the two structures it needs to check one file, laid out as in
/// wintrust.h and passed by pointer.
/// </summary>
internal static partial class TrustNativeMethods
{
    #region Constants
    internal const uint UiNone = 2;
    internal const uint RevokeNone = 0;
    internal const uint ChoiceFile = 1;
    internal const uint StateActionVerify = 1;
    internal const uint StateActionClose = 2;
    internal const uint CacheOnlyUrlRetrieval = 0x00001000;
    #endregion

    #region Static Fields
    /// <summary>
    /// WINTRUST_ACTION_GENERIC_VERIFY_V2: the Authenticode policy.
    /// </summary>
    internal static readonly Guid GenericVerifyV2 = new Guid("00AAC56B-CD44-11d0-8CC2-00C04FC295EE");
    #endregion

    #region Static Methods
    [LibraryImport("wintrust.dll")]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    internal static unsafe partial int WinVerifyTrust(nint window, Guid* action, void* data);
    #endregion

    [StructLayout(LayoutKind.Sequential)]
    internal unsafe struct WintrustFileInfo
    {
        internal uint Size;
        internal char* FilePath;
        internal nint File;
        internal Guid* KnownSubject;
    }

    [StructLayout(LayoutKind.Sequential)]
    internal unsafe struct WintrustData
    {
        internal uint Size;
        internal void* PolicyCallbackData;
        internal void* SipClientData;
        internal uint UiChoice;
        internal uint RevocationChecks;
        internal uint UnionChoice;
        internal WintrustFileInfo* File;
        internal uint StateAction;
        internal nint StateData;
        internal char* UrlReference;
        internal uint ProviderFlags;
        internal uint UiContext;
        internal void* SignatureSettings;
    }
}
