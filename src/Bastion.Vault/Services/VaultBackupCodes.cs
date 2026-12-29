using System.Globalization;
using System.Text.RegularExpressions;
using Bastion.Vault.Enums;
using Bastion.Vault.Format;
using Bastion.Vault.Model;

namespace Bastion.Vault.Services;

/// <summary>
/// A site's two-factor backup codes, kept in the item they belong to. Each code is its own
/// encrypted field of kind <see cref="VaultFieldKind.BackupCode"/>, with the date it was
/// marked used. Replacing the codes keeps the old set in the item's history as one entry.
/// </summary>
public static partial class VaultBackupCodes
{
    #region Constants
    public const int MaximumCount = 100;
    public const int MaximumCodeLength = 64;
    private const int MinimumCodeLength = 4;
    private const int LowShare = 5;
    private const int LowAtLeast = 2;
    #endregion

    #region Static Methods
    /// <summary>
    /// Reads codes from pasted text or a saved file. Each line is a code, and so is each
    /// group on a line set apart by a tab or two or more spaces. Numbering such as "1." is
    /// dropped. A code has a digit and at most one space inside it ("1234 5678"), so headings
    /// and sentences in a saved file are skipped. Repeated codes count once.
    /// </summary>
    public static List<string> Parse(string text)
    {
        List<string> codes = [];
        HashSet<string> seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        foreach (string line in text.Split(['\r', '\n']))
        {
            foreach (string group in GroupSeparator().Split(line.Trim()))
            {
                string code = Numbering().Replace(group.Trim(), string.Empty).Trim();

                if (!IsCode(code) || !seen.Add(code))
                    continue;

                codes.Add(code);

                if (codes.Count == MaximumCount)
                    return codes;
            }
        }

        return codes;
    }

    public static List<VaultField> Codes(VaultItem item)
    {
        return [.. item.Fields.Where(field => field.Kind == VaultFieldKind.BackupCode)];
    }

    public static int Left(VaultItem item)
    {
        return item.Fields.Count(field => field.Kind == VaultFieldKind.BackupCode && field.UsedAt == null);
    }

    /// <summary>
    /// True when few enough codes are left that the person should get new ones: two, or a
    /// fifth of the set when that is more.
    /// </summary>
    public static bool IsLow(int left, int total)
    {
        return total > 0 && left <= Math.Max(LowAtLeast, total / LowShare);
    }

    /// <summary>
    /// Puts <paramref name="codes"/> in place of the item's backup codes. The codes it had
    /// go into its history, one per line, so a code that still works is never lost.
    /// </summary>
    public static void Replace(VaultItem item, IReadOnlyList<string> codes, DateTimeOffset now)
    {
        List<VaultField> old = Codes(item);

        if (old.Count > 0)
        {
            string earlier = string.Join("\n", old.Select(field => field.Value.Reveal()));
            item.History.Insert(0, new VaultHistoryEntry(now, VaultFieldNames.BackupCodes, SecretText.FromString(earlier)));

            while (item.History.Count > VaultLimits.MaximumHistoryCount)
            {
                item.History[^1].Dispose();
                item.History.RemoveAt(item.History.Count - 1);
            }

            foreach (VaultField field in old)
            {
                item.Fields.Remove(field);
                field.Dispose();
            }
        }

        for (int index = 0; index < codes.Count && index < MaximumCount; index++)
            item.Fields.Add(new VaultField(VaultFieldNames.BackupCodePrefix + (index + 1).ToString(CultureInfo.InvariantCulture), VaultFieldKind.BackupCode, SecretText.FromString(codes[index])));
    }

    private static bool IsCode(string code)
    {
        if (code.Length < MinimumCodeLength || code.Length > MaximumCodeLength)
            return false;

        if (!code.Any(char.IsAsciiDigit))
            return false;

        string[] words = code.Split(' ');
        return words.Length <= 2 && words.All(word => word.Length > 0 && word.All(character => char.IsAsciiLetterOrDigit(character) || character is '-' or '_' or '.'));
    }

    [GeneratedRegex(@"\t+| {2,}")]
    private static partial Regex GroupSeparator();

    [GeneratedRegex(@"^(\d{1,3}[.)]|[-*•])\s+")]
    private static partial Regex Numbering();
    #endregion
}
