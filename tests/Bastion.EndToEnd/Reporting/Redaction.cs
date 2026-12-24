namespace Bastion.EndToEnd.Reporting;

/// <summary>
/// Keeps the test machine's account out of everything the run writes: the user name is
/// part of the credentials the host was given, so the profile folder and the name are
/// replaced before a line reaches the log or the report.
/// </summary>
public static class Redaction
{
    #region Static Fields
    private static readonly string profile = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
    private static readonly string userName = Environment.UserName;
    private static readonly string domainUser = $"{Environment.UserDomainName}\\{Environment.UserName}";
    #endregion

    #region Static Methods
    public static string Apply(string text)
    {
        string result = text;

        if (profile.Length > 0)
            result = result.Replace(profile, "%USERPROFILE%", StringComparison.OrdinalIgnoreCase);

        result = result.Replace(domainUser, "%USER%", StringComparison.OrdinalIgnoreCase);

        if (userName.Length > 2)
            result = result.Replace(userName, "%USER%", StringComparison.OrdinalIgnoreCase);

        return result;
    }
    #endregion
}
