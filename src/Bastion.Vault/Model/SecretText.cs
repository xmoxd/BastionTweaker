using System.Security.Cryptography;
using System.Text;

namespace Bastion.Vault.Model;

/// <summary>
/// A value held as UTF-8 bytes in a pinned array, so it can be zeroed when the item is
/// closed or the vault locks. Turning it into a string (to show or copy it) makes a copy
/// .NET cannot wipe; callers do that only at the moment a person asks to see or copy it.
/// </summary>
public sealed class SecretText : IDisposable
{
    #region Fields
    private byte[] bytes;
    #endregion

    #region Properties
    public ReadOnlySpan<byte> Bytes
    {
        get
        {
            return bytes;
        }
    }

    public int Length
    {
        get
        {
            return bytes.Length;
        }
    }

    public bool IsEmpty
    {
        get
        {
            return bytes.Length == 0;
        }
    }
    #endregion

    public SecretText(ReadOnlySpan<byte> utf8)
    {
        bytes = GC.AllocateArray<byte>(utf8.Length, pinned: true);
        utf8.CopyTo(bytes);
    }

    #region Public Methods
    public string Reveal()
    {
        return Encoding.UTF8.GetString(bytes);
    }

    public SecretText Copy()
    {
        return new SecretText(bytes);
    }

    public bool ContentEquals(SecretText other)
    {
        return CryptographicOperations.FixedTimeEquals(bytes, other.bytes);
    }

    public void Dispose()
    {
        CryptographicOperations.ZeroMemory(bytes);
        bytes = [];
    }
    #endregion

    #region Static Methods
    public static SecretText FromString(string value)
    {
        byte[] buffer = Encoding.UTF8.GetBytes(value);

        try
        {
            return new SecretText(buffer);
        }
        finally
        {
            CryptographicOperations.ZeroMemory(buffer);
        }
    }

    public static SecretText Empty()
    {
        return new SecretText([]);
    }
    #endregion
}
