using System.Text.RegularExpressions;
using Bastion.Vault.Services;

namespace Bastion.Presentation.Services;

/// <summary>
/// Makes crash and problem details safe to keep and to copy: a folder in someone's profile
/// becomes %USERPROFILE%, the build machine's part of a source path is cut, email addresses
/// are removed, and anything shaped like a token or a private key is replaced by its name.
///
/// Flow: text -> source paths -> profile folders -> email addresses -> secrets -> safe text
/// </summary>
public static partial class CrashTextScrubber
{
    #region Constants
    private const string ProfilePlaceholder = "%USERPROFILE%";
    private const string EmailPlaceholder = "[email address removed]";
    #endregion

    #region Static Methods
    public static string Scrub(string text)
    {
        if (string.IsNullOrEmpty(text))
            return string.Empty;

        // Source paths first, so a repository inside a profile keeps only its src\ part.
        string scrubbed = SourceFolder().Replace(text, " in ");
        scrubbed = ProfileFolder().Replace(scrubbed, ProfilePlaceholder);
        scrubbed = EmailAddress().Replace(scrubbed, EmailPlaceholder);
        return SecretPatterns.Redact(scrubbed);
    }
    #endregion

    #region Private Methods
    // C:\Users\<name> and \\?\C:\Users\<name>, with any drive letter.
    [GeneratedRegex(@"(?:\\\\\?\\)?\b[A-Za-z]:\\Users\\[^\\/\r\n:*?""<>|]+", RegexOptions.CultureInvariant | RegexOptions.IgnoreCase, 1000)]
    private static partial Regex ProfileFolder();

    // "in D:\a\repo\src\Bastion.App\App.xaml.cs:line 12" keeps "in src\Bastion.App\App.xaml.cs:line 12".
    [GeneratedRegex(@" in [A-Za-z]:\\[^\r\n]*?\\(?=(?:src|tests)\\)", RegexOptions.CultureInvariant | RegexOptions.IgnoreCase, 1000)]
    private static partial Regex SourceFolder();

    [GeneratedRegex(@"\b[A-Za-z0-9._%+\-]+@[A-Za-z0-9.\-]+\.[A-Za-z]{2,}\b", RegexOptions.CultureInvariant, 1000)]
    private static partial Regex EmailAddress();
    #endregion
}
