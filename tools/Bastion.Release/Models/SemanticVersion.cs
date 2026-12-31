using System.Globalization;
using Bastion.Release.Enums;

namespace Bastion.Release.Models;

/// <summary>
/// A major.minor.patch version, written and read without a v prefix or a pre-release part.
/// </summary>
public sealed record SemanticVersion(int Major, int Minor, int Patch)
{
    #region Public Methods
    public SemanticVersion Bump(ReleaseBump bump)
    {
        return bump switch
        {
            ReleaseBump.Major => new SemanticVersion(Major + 1, 0, 0),
            ReleaseBump.Minor => new SemanticVersion(Major, Minor + 1, 0),
            ReleaseBump.Patch => new SemanticVersion(Major, Minor, Patch + 1),
            _ => this
        };
    }

    /// <summary>
    /// True when this version comes after the other one: a larger major number, or the same
    /// major and a larger minor number, or both the same and a larger patch number.
    /// </summary>
    public bool IsAfter(SemanticVersion other)
    {
        if (Major != other.Major)
            return Major > other.Major;

        if (Minor != other.Minor)
            return Minor > other.Minor;

        return Patch > other.Patch;
    }
    #endregion

    #region Override Methods
    public override string ToString()
    {
        return string.Create(CultureInfo.InvariantCulture, $"{Major}.{Minor}.{Patch}");
    }
    #endregion

    #region Static Methods
    /// <summary>
    /// Reads 1.2.3 or v1.2.3; returns null for anything else.
    /// </summary>
    public static SemanticVersion? TryParse(string? text)
    {
        if (string.IsNullOrWhiteSpace(text))
            return null;

        string trimmed = text.Trim();

        if (trimmed.StartsWith('v') || trimmed.StartsWith('V'))
            trimmed = trimmed[1..];

        string[] parts = trimmed.Split('.');

        if (parts.Length != 3)
            return null;

        int[] numbers = new int[3];

        for (int index = 0; index < parts.Length; index++)
        {
            if (!int.TryParse(parts[index], NumberStyles.None, CultureInfo.InvariantCulture, out numbers[index]))
                return null;
        }

        return new SemanticVersion(numbers[0], numbers[1], numbers[2]);
    }
    #endregion
}
