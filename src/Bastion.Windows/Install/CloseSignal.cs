using System.ComponentModel;
using System.Runtime.InteropServices;
using System.Security.AccessControl;
using System.Security.Principal;
using Microsoft.Win32.SafeHandles;

namespace Bastion.Windows.Install;

/// <summary>
/// The close request the setup program and the uninstaller send before they replace or
/// remove the installed files: a named kernel event, Global\BastionTweaker-Close. When it is
/// set, the app closes its window and the background program stops, each the way it does
/// when asked to close, so a game session puts every program back and the vault locks.
///
/// Only administrators and SYSTEM can set it: its access list lets everyone else only wait
/// on it, and the creator's own owner rights are limited to waiting too. It carries no
/// data: the only thing it can do is ask Bastion to close. A listener that finds the event
/// already made by someone other than the Administrators group or SYSTEM, or with an
/// access list that lets anyone else set it, does not listen to it; the setup program then
/// falls back on Windows' Restart Manager.
/// </summary>
public sealed class CloseSignal : IDisposable
{
    #region Constants
    public const string DefaultName = @"Global\BastionTweaker-Close";

    /// <summary>
    /// Administrators and SYSTEM: every right. Authenticated users and the owner: wait only.
    /// "P" stops the parent's entries from being added.
    /// </summary>
    public const string AccessList = "D:P(A;;0x1F0003;;;BA)(A;;0x1F0003;;;SY)(A;;0x100000;;;AU)(A;;0x100000;;;OW)";

    /// <summary>
    /// Every right that sets the event or changes who may: EVENT_MODIFY_STATE, DELETE,
    /// WRITE_DAC, WRITE_OWNER, GENERIC_ALL and GENERIC_WRITE.
    /// </summary>
    private const int ChangeRights = 0x0002 | 0x00010000 | 0x00040000 | 0x00080000 | 0x10000000 | 0x40000000;
    #endregion

    #region Static Fields
    private static readonly SecurityIdentifier administrators = new SecurityIdentifier(WellKnownSidType.BuiltinAdministratorsSid, null);
    private static readonly SecurityIdentifier system = new SecurityIdentifier(WellKnownSidType.LocalSystemSid, null);
    #endregion

    #region Fields
    private readonly SignalWaitHandle handle;
    private readonly RegisteredWaitHandle registration;
    #endregion

    private CloseSignal(SafeWaitHandle handle, Action closeRequested)
    {
        this.handle = new SignalWaitHandle(handle);
        registration = ThreadPool.RegisterWaitForSingleObject(this.handle, (state, timedOut) => closeRequested(), null, Timeout.Infinite, true);
    }

    #region Interface Implementations
    void IDisposable.Dispose()
    {
        registration.Unregister(null);
        handle.Dispose();
    }
    #endregion

    #region Static Methods
    /// <summary>
    /// Starts listening; <paramref name="closeRequested"/> runs once, on a pool thread, when
    /// the request is sent. Null when the event cannot be trusted or made.
    /// </summary>
    public static CloseSignal? Listen(Action closeRequested)
    {
        return Listen(DefaultName, closeRequested);
    }

    public static CloseSignal? Listen(string name, Action closeRequested)
    {
        if (!CloseSignalNativeMethods.ConvertStringSecurityDescriptorToSecurityDescriptor(AccessList, CloseSignalNativeMethods.SddlRevision, out nint descriptor, out _))
            return null;

        SafeWaitHandle created;
        int error;

        try
        {
            CloseSignalNativeMethods.SecurityAttributes attributes = new CloseSignalNativeMethods.SecurityAttributes { Length = Marshal.SizeOf<CloseSignalNativeMethods.SecurityAttributes>(), SecurityDescriptor = descriptor };
            created = CloseSignalNativeMethods.CreateEventEx(ref attributes, name, CloseSignalNativeMethods.CreateEventManualReset, CloseSignalNativeMethods.Synchronize | CloseSignalNativeMethods.ReadControl);
            error = Marshal.GetLastPInvokeError();
        }
        finally
        {
            CloseSignalNativeMethods.LocalFree(descriptor);
        }

        if (created.IsInvalid)
        {
            created.Dispose();
            return null;
        }

        if (error == CloseSignalNativeMethods.ErrorAlreadyExists && FindProblem(created) != null)
        {
            created.Dispose();
            return null;
        }

        return new CloseSignal(created, closeRequested);
    }

    /// <summary>
    /// Sets the event, as the setup program does. False when it does not exist or this
    /// process may not set it.
    /// </summary>
    public static bool Send(string name)
    {
        using SafeWaitHandle opened = CloseSignalNativeMethods.OpenEvent(CloseSignalNativeMethods.EventModifyState, false, name);

        if (opened.IsInvalid)
            return false;

        return CloseSignalNativeMethods.SetEvent(opened);
    }

    /// <summary>
    /// Clears the event again, as the setup program does once Bastion has closed, so a copy
    /// started afterwards is not asked to close.
    /// </summary>
    public static bool Reset(string name)
    {
        using SafeWaitHandle opened = CloseSignalNativeMethods.OpenEvent(CloseSignalNativeMethods.EventModifyState, false, name);

        if (opened.IsInvalid)
            return false;

        return CloseSignalNativeMethods.ResetEvent(opened);
    }

    /// <summary>
    /// Null when an event someone else made is owned by the Administrators group or SYSTEM
    /// and only those two can set it or change who may; otherwise the reason.
    /// </summary>
    public static string? FindProblem(SafeWaitHandle existing)
    {
        const uint information = CloseSignalNativeMethods.OwnerSecurityInformation | CloseSignalNativeMethods.DaclSecurityInformation;
        CloseSignalNativeMethods.GetKernelObjectSecurity(existing, information, null, 0, out uint needed);

        if (needed == 0)
            return new Win32Exception(Marshal.GetLastPInvokeError()).Message;

        byte[] buffer = new byte[needed];

        if (!CloseSignalNativeMethods.GetKernelObjectSecurity(existing, information, buffer, needed, out _))
            return new Win32Exception(Marshal.GetLastPInvokeError()).Message;

        return FindProblem(new RawSecurityDescriptor(buffer, 0));
    }

    public static string? FindProblem(RawSecurityDescriptor descriptor)
    {
        if (descriptor.Owner == null || !IsTrusted(descriptor.Owner))
            return "The close request was made by an account other than the Administrators group or SYSTEM.";

        if (descriptor.DiscretionaryAcl == null)
            return "The close request has no access list, so anyone could send it.";

        foreach (GenericAce ace in descriptor.DiscretionaryAcl)
        {
            if (ace is not QualifiedAce known || known.AceQualifier != AceQualifier.AccessAllowed)
                continue;

            if ((known.AccessMask & ChangeRights) == 0)
                continue;

            if (!IsTrusted(known.SecurityIdentifier))
                return $"{known.SecurityIdentifier.Value} could send the close request.";
        }

        return null;
    }

    private static bool IsTrusted(SecurityIdentifier sid)
    {
        return sid.Equals(administrators) || sid.Equals(system);
    }
    #endregion

    /// <summary>
    /// Lets the thread pool wait on the event's handle.
    /// </summary>
    private sealed class SignalWaitHandle : WaitHandle
    {
        public SignalWaitHandle(SafeWaitHandle handle)
        {
            SafeWaitHandle = handle;
        }
    }
}
