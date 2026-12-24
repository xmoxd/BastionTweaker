using System.Text.Json;
using Bastion.Core.Models;
using Bastion.Core.Persistence;

namespace Bastion.Core.Services;

/// <summary>
/// Reads and writes the personal History list. The file is read back as untrusted input:
/// it is size-limited, entries with missing or oversized fields are dropped, control
/// characters are taken out of subjects, and only the newest entries are kept.
/// </summary>
public static class PersonalJournalCodec
{
    #region Constants
    public const int MaximumBytes = 2 * 1024 * 1024;
    public const int MaximumEntries = 2_000;
    public const int MaximumSubjectLength = 120;
    private const int MaximumIdLength = 64;
    #endregion

    #region Static Methods
    public static byte[] Serialize(IReadOnlyList<PersonalChange> changes)
    {
        return DataFileReader.Write(PersonalDataFormats.PersonalHistory, [.. changes.TakeLast(MaximumEntries)]);
    }

    public static List<PersonalChange> Parse(ReadOnlySpan<byte> json)
    {
        return TryParse(json) ?? [];
    }

    /// <summary>
    /// Null when the file cannot be read at all, so the caller can set it aside; entries
    /// that break the limits are dropped from a file that can.
    /// </summary>
    public static List<PersonalChange>? TryParse(ReadOnlySpan<byte> json)
    {
        if (json.Length > MaximumBytes)
            return null;

        List<PersonalChange>? changes = DataFileReader.Read(PersonalDataFormats.PersonalHistory, json).Value;

        if (changes == null)
            return null;

        List<PersonalChange> clean = [];

        foreach (PersonalChange? change in changes.TakeLast(MaximumEntries))
        {
            if (change?.Id == null || change.Subject == null || change.Id.Length > MaximumIdLength)
                continue;

            if (!Enum.IsDefined(change.Area) || !Enum.IsDefined(change.Action))
                continue;

            clean.Add(change with { Subject = CleanSubject(change.Subject) });
        }

        return clean;
    }

    /// <summary>
    /// A subject as it may be recorded: no control characters, at most 120 characters.
    /// </summary>
    public static string CleanSubject(string subject)
    {
        string plain = new string([.. subject.Where(character => !char.IsControl(character))]).Trim();
        return plain.Length <= MaximumSubjectLength ? plain : plain[..MaximumSubjectLength];
    }
    #endregion
}
