using System.Runtime.InteropServices;
using Microsoft.Win32.SafeHandles;

namespace Bastion.Windows.Install;

/// <summary>
/// The kernel event calls the close request needs, as in synchapi.h, sddl.h and
/// securitybaseapi.h.
/// </summary>
internal static partial class CloseSignalNativeMethods
{
    #region Constants
    internal const uint Synchronize = 0x00100000;
    internal const uint EventModifyState = 0x0002;
    internal const uint ReadControl = 0x00020000;
    internal const uint CreateEventManualReset = 0x00000001;
    internal const uint SddlRevision = 1;
    internal const uint OwnerSecurityInformation = 0x00000001;
    internal const uint DaclSecurityInformation = 0x00000004;
    internal const int ErrorAlreadyExists = 183;
    #endregion

    #region Static Methods
    [LibraryImport("kernel32.dll", EntryPoint = "CreateEventExW", SetLastError = true, StringMarshalling = StringMarshalling.Utf16)]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    internal static partial SafeWaitHandle CreateEventEx(ref SecurityAttributes attributes, string name, uint flags, uint desiredAccess);

    [LibraryImport("kernel32.dll", EntryPoint = "OpenEventW", SetLastError = true, StringMarshalling = StringMarshalling.Utf16)]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    internal static partial SafeWaitHandle OpenEvent(uint desiredAccess, [MarshalAs(UnmanagedType.Bool)] bool inheritHandle, string name);

    [LibraryImport("kernel32.dll", SetLastError = true)]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    [return: MarshalAs(UnmanagedType.Bool)]
    internal static partial bool SetEvent(SafeWaitHandle handle);

    [LibraryImport("kernel32.dll", SetLastError = true)]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    [return: MarshalAs(UnmanagedType.Bool)]
    internal static partial bool ResetEvent(SafeWaitHandle handle);

    [LibraryImport("kernel32.dll")]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    internal static partial nint LocalFree(nint memory);

    [LibraryImport("advapi32.dll", EntryPoint = "ConvertStringSecurityDescriptorToSecurityDescriptorW", SetLastError = true, StringMarshalling = StringMarshalling.Utf16)]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    [return: MarshalAs(UnmanagedType.Bool)]
    internal static partial bool ConvertStringSecurityDescriptorToSecurityDescriptor(string descriptor, uint revision, out nint securityDescriptor, out uint size);

    [LibraryImport("advapi32.dll", SetLastError = true)]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    [return: MarshalAs(UnmanagedType.Bool)]
    internal static partial bool GetKernelObjectSecurity(SafeWaitHandle handle, uint requestedInformation, [Out] byte[]? descriptor, uint length, out uint lengthNeeded);
    #endregion

    [StructLayout(LayoutKind.Sequential)]
    internal struct SecurityAttributes
    {
        internal int Length;
        internal nint SecurityDescriptor;
        internal int InheritHandle;
    }
}
