using System.Security.Cryptography;
using System.Text;

namespace Bastion.Vault.Crypto;

/// <summary>
/// The recovery key: 160 random bits written as 32 Base32 characters (RFC 4648 alphabet)
/// in eight groups of four, such as "K7QD-4MZP-…". Reading it ignores case, spaces and
/// dashes. It is shown once and never stored; only the vault key wrapped by it is.
/// </summary>
public static class RecoveryKey
{
    #region Constants
    public const int ByteLength = 20;
    private const int CharacterCount = 32;
    private const int GroupSize = 4;
    private const string Alphabet = "ABCDEFGHIJKLMNOPQRSTUVWXYZ234567";
    #endregion

    #region Static Methods
    public static byte[] Generate()
    {
        return RandomNumberGenerator.GetBytes(ByteLength);
    }

    public static string Format(ReadOnlySpan<byte> key)
    {
        if (key.Length != ByteLength)
            throw new ArgumentException("A recovery key is 20 bytes.", nameof(key));

        StringBuilder text = new StringBuilder(CharacterCount + CharacterCount / GroupSize);
        int buffer = 0;
        int bits = 0;
        int written = 0;

        foreach (byte value in key)
        {
            buffer = (buffer << 8) | value;
            bits += 8;

            while (bits >= 5)
            {
                if (written > 0 && written % GroupSize == 0)
                    text.Append('-');

                text.Append(Alphabet[(buffer >> (bits - 5)) & 31]);
                bits -= 5;
                written++;
            }
        }

        return text.ToString();
    }

    /// <summary>
    /// The key's bytes, or null when the text is not 32 Base32 characters.
    /// </summary>
    public static byte[]? Parse(string text)
    {
        byte[] key = new byte[ByteLength];
        int buffer = 0;
        int bits = 0;
        int read = 0;
        int written = 0;

        foreach (char character in text)
        {
            if (character == '-' || char.IsWhiteSpace(character))
                continue;

            int value = Alphabet.IndexOf(char.ToUpperInvariant(character), StringComparison.Ordinal);

            if (value < 0 || read == CharacterCount)
            {
                CryptographicOperations.ZeroMemory(key);
                return null;
            }

            buffer = (buffer << 5) | value;
            bits += 5;
            read++;

            if (bits >= 8)
            {
                key[written++] = (byte)(buffer >> (bits - 8));
                bits -= 8;
            }
        }

        if (read != CharacterCount)
        {
            CryptographicOperations.ZeroMemory(key);
            return null;
        }

        return key;
    }
    #endregion
}
