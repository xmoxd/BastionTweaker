using System.Runtime.InteropServices;
using Windows.Win32;
using Windows.Win32.Foundation;
using Windows.Win32.Security.Cryptography;

namespace Bastion.Windows.UserFiles;

/// <summary>
/// Windows data protection for the current user: what it protects only that user, signed
/// in, can read back. Call it inside <see cref="IDesktopUserRights.Run{T}"/> so "the
/// current user" is the person at the desktop, not the administrator Bastion runs as.
/// </summary>
public static unsafe class UserDataProtection
{
    #region Constants
    private const uint UiForbidden = 0x1;
    #endregion

    #region Static Methods
    public static byte[] Protect(ReadOnlySpan<byte> contents, ReadOnlySpan<byte> purpose)
    {
        fixed (byte* data = contents)
        fixed (byte* entropy = purpose)
        {
            CRYPT_INTEGER_BLOB input = new CRYPT_INTEGER_BLOB { cbData = (uint)contents.Length, pbData = data };
            CRYPT_INTEGER_BLOB extra = new CRYPT_INTEGER_BLOB { cbData = (uint)purpose.Length, pbData = entropy };
            CRYPT_INTEGER_BLOB output = default;

            if (!PInvoke.CryptProtectData(&input, null, &extra, null, null, UiForbidden, &output))
                throw new IOException("Windows could not protect the data for your account.", Marshal.GetLastWin32Error());

            return TakeOutput(output);
        }
    }

    /// <summary>
    /// The original bytes, or null when they were protected for another user or purpose,
    /// or changed since.
    /// </summary>
    public static byte[]? Unprotect(ReadOnlySpan<byte> contents, ReadOnlySpan<byte> purpose)
    {
        fixed (byte* data = contents)
        fixed (byte* entropy = purpose)
        {
            CRYPT_INTEGER_BLOB input = new CRYPT_INTEGER_BLOB { cbData = (uint)contents.Length, pbData = data };
            CRYPT_INTEGER_BLOB extra = new CRYPT_INTEGER_BLOB { cbData = (uint)purpose.Length, pbData = entropy };
            CRYPT_INTEGER_BLOB output = default;

            if (!PInvoke.CryptUnprotectData(&input, null, &extra, null, null, UiForbidden, &output))
                return null;

            return TakeOutput(output);
        }
    }

    private static byte[] TakeOutput(CRYPT_INTEGER_BLOB output)
    {
        try
        {
            return new ReadOnlySpan<byte>(output.pbData, (int)output.cbData).ToArray();
        }
        finally
        {
            new Span<byte>(output.pbData, (int)output.cbData).Clear();
            PInvoke.LocalFree((HLOCAL)(nint)output.pbData);
        }
    }
    #endregion
}
