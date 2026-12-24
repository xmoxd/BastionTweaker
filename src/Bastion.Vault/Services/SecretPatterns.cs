using System.Text.RegularExpressions;
using Bastion.Vault.Enums;

namespace Bastion.Vault.Services;

/// <summary>
/// The shapes of secrets: well-known token formats, private key headers and key or
/// certificate file names. Used by "Quick add" to suggest a type and by the exposed
/// secrets scan. Matching never keeps the matched text, only which kind matched.
/// </summary>
public static partial class SecretPatterns
{
    #region Static Fields
    private static readonly string[] keyFileExtensions = [".pfx", ".p12", ".pem", ".key", ".ppk"];
    private static readonly string[] certificateExtensions = [".pfx", ".p12", ".cer", ".crt"];
    #endregion

    #region Static Methods
    public static bool IsKeyOrCertificateFileName(string fileName)
    {
        string extension = Path.GetExtension(fileName);
        return keyFileExtensions.Contains(extension, StringComparer.OrdinalIgnoreCase);
    }

    public static bool IsCertificateFileName(string fileName)
    {
        return certificateExtensions.Contains(Path.GetExtension(fileName), StringComparer.OrdinalIgnoreCase);
    }

    public static bool ContainsPrivateKeyHeader(string text)
    {
        return PrivateKeyHeader().IsMatch(text);
    }

    /// <summary>
    /// The name of the first token format found in the text, or null. The value itself is
    /// not returned.
    /// </summary>
    public static string? FindTokenKind(string text)
    {
        foreach ((string kind, Regex pattern) in Tokens())
        {
            if (pattern.IsMatch(text))
                return kind;
        }

        return null;
    }

    /// <summary>
    /// The type "Quick add" suggests for pasted text.
    /// </summary>
    /// <summary>
    /// The kind of the first token-shaped string in the text and the line it is on,
    /// counted from 1, or null. The matched value itself is never returned.
    /// </summary>
    public static (string Kind, int Line)? FindToken(string text)
    {
        foreach ((string kind, Regex pattern) in Tokens())
        {
            Match match = pattern.Match(text);

            if (match.Success)
                return (kind, LineOf(text, match.Index));
        }

        return null;
    }

    /// <summary>
    /// The text with every token-shaped string and every private-key header replaced by
    /// the name of what was there, such as "[GitHub token removed]".
    /// </summary>
    public static string Redact(string text)
    {
        string redacted = text;

        foreach ((string kind, Regex pattern) in Tokens())
            redacted = pattern.Replace(redacted, $"[{kind} removed]");

        return PrivateKeyHeader().Replace(redacted, "[private key removed]");
    }

    /// <summary>
    /// The line, counted from 1, of the first private-key header in the text, or 0.
    /// </summary>
    public static int PrivateKeyHeaderLine(string text)
    {
        Match match = PrivateKeyHeader().Match(text);
        return match.Success ? LineOf(text, match.Index) : 0;
    }

    public static VaultItemType Suggest(string text)
    {
        string trimmed = text.Trim();

        if (ContainsPrivateKeyHeader(trimmed) || trimmed.StartsWith("-----BEGIN CERTIFICATE-----", StringComparison.Ordinal))
            return VaultItemType.Certificate;

        if (FindTokenKind(trimmed) != null)
            return VaultItemType.AccessToken;

        if (trimmed.Contains('\n', StringComparison.Ordinal) || trimmed.Length > 200 || trimmed.Contains(' ', StringComparison.Ordinal))
            return VaultItemType.SecureNote;

        return VaultItemType.Password;
    }

    private static int LineOf(string text, int index)
    {
        return text.AsSpan(0, index).Count('\n') + 1;
    }

    private static IEnumerable<(string Kind, Regex Pattern)> Tokens()
    {
        yield return ("GitHub token", GitHubToken());
        yield return ("GitLab token", GitLabToken());
        yield return ("AWS access key", AwsAccessKey());
        yield return ("Slack token", SlackToken());
        yield return ("Stripe key", StripeKey());
        yield return ("Google API key", GoogleApiKey());
        yield return ("OpenAI or Anthropic key", AiKey());
        yield return ("npm token", NpmToken());
        yield return ("JSON web token", JsonWebToken());
        yield return ("Azure connection string", AzureConnectionString());
    }

    [GeneratedRegex(@"-----BEGIN (?:RSA |EC |DSA |OPENSSH |ENCRYPTED )?PRIVATE KEY-----|PuTTY-User-Key-File-\d:", RegexOptions.CultureInvariant, 1000)]
    private static partial Regex PrivateKeyHeader();

    [GeneratedRegex(@"\b(?:gh[pousr]_[A-Za-z0-9]{36,255}|github_pat_[A-Za-z0-9_]{22,255})\b", RegexOptions.CultureInvariant, 1000)]
    private static partial Regex GitHubToken();

    [GeneratedRegex(@"\bglpat-[A-Za-z0-9_\-]{20,}\b", RegexOptions.CultureInvariant, 1000)]
    private static partial Regex GitLabToken();

    [GeneratedRegex(@"\b(?:AKIA|ASIA)[A-Z0-9]{16}\b", RegexOptions.CultureInvariant, 1000)]
    private static partial Regex AwsAccessKey();

    [GeneratedRegex(@"\bxox[abprs]-[A-Za-z0-9\-]{10,}\b", RegexOptions.CultureInvariant, 1000)]
    private static partial Regex SlackToken();

    [GeneratedRegex(@"\b(?:sk|rk)_(?:live|test)_[A-Za-z0-9]{16,}\b", RegexOptions.CultureInvariant, 1000)]
    private static partial Regex StripeKey();

    [GeneratedRegex(@"\bAIza[0-9A-Za-z_\-]{35}\b", RegexOptions.CultureInvariant, 1000)]
    private static partial Regex GoogleApiKey();

    [GeneratedRegex(@"\bsk-(?:ant-|proj-)?[A-Za-z0-9_\-]{20,}\b", RegexOptions.CultureInvariant, 1000)]
    private static partial Regex AiKey();

    [GeneratedRegex(@"\bnpm_[A-Za-z0-9]{36}\b", RegexOptions.CultureInvariant, 1000)]
    private static partial Regex NpmToken();

    [GeneratedRegex(@"\beyJ[A-Za-z0-9_\-]{10,}\.eyJ[A-Za-z0-9_\-]{10,}\.[A-Za-z0-9_\-]{10,}\b", RegexOptions.CultureInvariant, 1000)]
    private static partial Regex JsonWebToken();

    [GeneratedRegex(@"AccountKey=[A-Za-z0-9+/=]{40,}", RegexOptions.CultureInvariant, 1000)]
    private static partial Regex AzureConnectionString();
    #endregion
}
