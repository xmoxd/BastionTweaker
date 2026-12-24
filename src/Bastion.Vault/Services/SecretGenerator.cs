using System.Buffers.Text;
using System.Security.Cryptography;
using Bastion.Vault.Enums;

namespace Bastion.Vault.Services;

/// <summary>
/// Passwords and tokens from the operating system's random number generator, each
/// character chosen uniformly (no modulo bias). Passwords include at least one of every
/// chosen character group.
/// </summary>
public static class SecretGenerator
{
    #region Constants
    private const string Lowercase = "abcdefghijkmnopqrstuvwxyz";
    private const string Uppercase = "ABCDEFGHJKLMNPQRSTUVWXYZ";
    private const string Digits = "23456789";
    private const string AllLowercase = "abcdefghijklmnopqrstuvwxyz";
    private const string AllUppercase = "ABCDEFGHIJKLMNOPQRSTUVWXYZ";
    private const string AllDigits = "0123456789";
    private const string Symbols = "!#$%&*+-=?@^_~";
    private const string TokenAlphabet = "ABCDEFGHIJKLMNOPQRSTUVWXYZabcdefghijklmnopqrstuvwxyz0123456789";
    public const int MinimumLength = 12;
    public const int MaximumLength = 128;
    public const int MinimumTokenBytes = 16;
    public const int MaximumTokenBytes = 64;
    #endregion

    #region Static Methods
    public static string Password(int length, bool uppercase, bool digits, bool symbols)
    {
        return Password(length, uppercase, true, digits, symbols, true);
    }

    /// <summary>
    /// A random password with at least one character from every chosen group. Lowercase
    /// letters are used when no group is chosen. Avoiding look-alikes leaves out 0, O, 1,
    /// l and I.
    /// </summary>
    public static string Password(int length, bool uppercase, bool lowercase, bool digits, bool symbols, bool avoidLookAlikes)
    {
        length = Math.Clamp(length, MinimumLength, MaximumLength);
        List<string> groups = [];

        if (lowercase || (!uppercase && !digits && !symbols))
            groups.Add(avoidLookAlikes ? Lowercase : AllLowercase);

        if (uppercase)
            groups.Add(avoidLookAlikes ? Uppercase : AllUppercase);

        if (digits)
            groups.Add(avoidLookAlikes ? Digits : AllDigits);

        if (symbols)
            groups.Add(Symbols);

        string all = string.Concat(groups);
        char[] result = new char[length];

        for (int index = 0; index < groups.Count; index++)
            result[index] = Pick(groups[index]);

        for (int index = groups.Count; index < length; index++)
            result[index] = Pick(all);

        RandomNumberGenerator.Shuffle(result.AsSpan());

        try
        {
            return new string(result);
        }
        finally
        {
            Array.Clear(result);
        }
    }

    /// <summary>
    /// A token of letters and digits with an optional prefix, such as "bst_".
    /// </summary>
    public static string Token(int length, string prefix)
    {
        length = Math.Clamp(length, 16, MaximumLength);
        return prefix + RandomNumberGenerator.GetString(TokenAlphabet, length);
    }

    /// <summary>
    /// A random token from the given number of random bytes, written as hex, URL-safe
    /// base64 or letters and digits, after an optional prefix.
    /// </summary>
    public static string Token(int randomBytes, TokenFormat format, string prefix)
    {
        randomBytes = Math.Clamp(randomBytes, MinimumTokenBytes, MaximumTokenBytes);
        byte[] bytes = RandomNumberGenerator.GetBytes(randomBytes);

        try
        {
            return prefix + format switch
            {
                TokenFormat.Hex => Convert.ToHexStringLower(bytes),
                TokenFormat.Base64Url => Base64Url.EncodeToString(bytes),
                _ => RandomNumberGenerator.GetString(TokenAlphabet, (int)Math.Ceiling(randomBytes * 8 / Math.Log2(TokenAlphabet.Length)))
            };
        }
        finally
        {
            CryptographicOperations.ZeroMemory(bytes);
        }
    }

    private static char Pick(string alphabet)
    {
        return alphabet[RandomNumberGenerator.GetInt32(alphabet.Length)];
    }
    #endregion
}
