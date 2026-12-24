using System.Text.RegularExpressions;
using Bastion.Release.Models;

namespace Bastion.Release.Services;

/// <summary>
/// Reads and writes the Version element of Directory.Build.props, leaving the rest of the
/// file as it is.
/// </summary>
public static partial class VersionFile
{
    #region Public Methods
    public static SemanticVersion? Read(string props)
    {
        Match match = VersionPattern().Match(props);
        return match.Success ? SemanticVersion.TryParse(match.Groups["version"].Value) : null;
    }

    public static string Write(string props, SemanticVersion version)
    {
        if (!VersionPattern().IsMatch(props))
            throw new InvalidOperationException("Directory.Build.props has no Version element.");

        return VersionPattern().Replace(props, "<Version>" + version + "</Version>", 1);
    }
    #endregion

    #region Static Methods
    [GeneratedRegex(@"<Version>(?<version>[^<]*)</Version>")]
    private static partial Regex VersionPattern();
    #endregion
}
