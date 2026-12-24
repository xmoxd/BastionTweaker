using Bastion.Vault.Enums;
using Bastion.Vault.Format;

namespace Bastion.Vault.Services;

/// <summary>
/// A rough strength estimate for the master password: fewer than 12 characters is refused
/// outright; above that, bits are estimated from the character groups used, less for
/// repeats, runs such as "abcd" or "1234", and common words. It is a guide, not a promise;
/// Argon2id is what makes guessing slow.
/// </summary>
public static class PasswordStrengthMeter
{
    #region Static Fields
    private static readonly string[] commonParts = ["password", "passwort", "qwerty", "azerty", "letmein", "welcome", "admin", "iloveyou", "monkey", "dragon", "123456", "abc123", "football", "baseball", "master", "login", "bastion"];
    #endregion

    #region Static Methods
    public static PasswordStrength Measure(ReadOnlySpan<char> password)
    {
        if (password.Length < VaultLimits.MasterPasswordMinimumLength)
            return PasswordStrength.TooShort;

        double bits = EstimateBits(password);

        if (bits < 45)
            return PasswordStrength.Weak;

        if (bits < 60)
            return PasswordStrength.Fair;

        return bits < 80 ? PasswordStrength.Good : PasswordStrength.Strong;
    }

    public static double EstimateBits(ReadOnlySpan<char> password)
    {
        int pool = 0;

        if (password.ContainsAnyInRange('a', 'z'))
            pool += 26;

        if (password.ContainsAnyInRange('A', 'Z'))
            pool += 26;

        if (password.ContainsAnyInRange('0', '9'))
            pool += 10;

        foreach (char character in password)
        {
            if (!char.IsAsciiLetterOrDigit(character))
            {
                pool += character > 127 ? 64 : 32;
                break;
            }
        }

        // Each character adds less when it repeats the previous one or continues a run.
        double effective = 0;

        for (int index = 0; index < password.Length; index++)
        {
            bool repeat = index > 0 && password[index] == password[index - 1];
            bool run = index > 0 && Math.Abs(password[index] - password[index - 1]) == 1;
            effective += repeat ? 0.2 : run ? 0.4 : 1.0;
        }

        double bits = effective * Math.Log2(Math.Max(pool, 2));
        string lower = new string(password).ToLowerInvariant();

        foreach (string part in commonParts)
        {
            if (lower.Contains(part, StringComparison.Ordinal))
                bits -= part.Length * 3.5;
        }

        return Math.Max(bits, 0);
    }
    #endregion
}
