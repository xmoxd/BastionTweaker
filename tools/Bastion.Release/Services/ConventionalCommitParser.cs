using System.Text.RegularExpressions;
using Bastion.Release.Models;

namespace Bastion.Release.Services;

/// <summary>
/// Reads a commit message in the Conventional Commits form. The subject is the first line;
/// a BREAKING CHANGE or BREAKING-CHANGE footer anywhere in the body marks it as breaking.
/// A message that does not follow the form is not a conventional commit.
/// </summary>
public static partial class ConventionalCommitParser
{
    #region Constants
    private const string BreakingFooter = "BREAKING CHANGE:";
    private const string BreakingFooterHyphen = "BREAKING-CHANGE:";
    #endregion

    #region Public Methods
    public static ConventionalCommit? Parse(string hash, string message)
    {
        string[] lines = message.Replace("\r\n", "\n", StringComparison.Ordinal).Split('\n');
        Match match = SubjectPattern().Match(lines[0].Trim());

        if (!match.Success)
            return null;

        bool breakingFooter = lines.Skip(1).Any(line => line.StartsWith(BreakingFooter, StringComparison.Ordinal) || line.StartsWith(BreakingFooterHyphen, StringComparison.Ordinal));
        string scope = match.Groups["scope"].Value;

        return new ConventionalCommit
        {
            Hash = hash,
            Type = match.Groups["type"].Value.ToLowerInvariant(),
            Scope = scope.Length == 0 ? null : scope,
            Description = match.Groups["description"].Value.Trim(),
            IsBreaking = match.Groups["bang"].Success || breakingFooter
        };
    }
    #endregion

    #region Static Methods
    [GeneratedRegex(@"^(?<type>[A-Za-z]+)(\((?<scope>[^()\s]+)\))?(?<bang>!)?: (?<description>\S.*)$")]
    private static partial Regex SubjectPattern();
    #endregion
}
