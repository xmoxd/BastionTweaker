using Bastion.Vault.Enums;
using Bastion.Vault.Interfaces;
using Bastion.Vault.Model;

namespace Bastion.Vault.Services;

/// <summary>
/// The exposed-secret scan, run only when asked: key and certificate files by name, and
/// text files that hold a private key header or a token-shaped string. A finding records
/// the path and the kind only; the matched text is dropped as soon as it is classified and
/// is never logged, journaled or returned.
/// </summary>
public sealed class ExposedSecretScanner
{
    #region Constants
    private const int TextLimit = 1024 * 1024;
    private const int FileLimit = 50_000;
    #endregion

    #region Static Fields
    private static readonly string[] textExtensions = [".txt", ".env", ".json", ".yml", ".yaml", ".xml", ".config", ".ini", ".cfg", ".conf", ".toml", ".properties", ".ps1", ".psm1", ".sh", ".bash", ".cmd", ".bat", ".md", ".log", ".csv", ".js", ".ts", ".py", ".rb", ".cs", ".tf", ".tfvars", ".npmrc", ".netrc", ".pem", ".key"];
    private static readonly string[] textFileNames = [".env", ".npmrc", ".netrc", ".git-credentials", "credentials", "id_rsa", "id_ed25519", "id_ecdsa"];
    #endregion

    #region Fields
    private readonly IScanFileSource source;
    #endregion

    public ExposedSecretScanner(IScanFileSource source)
    {
        this.source = source;
    }

    #region Public Methods
    public List<ExposedSecretFinding> Scan(IReadOnlyList<string> roots, IReadOnlySet<string> ignored, IProgress<int>? progress, CancellationToken cancellationToken)
    {
        List<ExposedSecretFinding> findings = [];
        int seen = 0;

        foreach (string root in roots)
        {
            foreach ((string path, long length) in source.Files(root, cancellationToken))
            {
                cancellationToken.ThrowIfCancellationRequested();

                if (++seen > FileLimit)
                    return findings;

                if (seen % 200 == 0)
                    progress?.Report(seen);

                if (ignored.Contains(path))
                    continue;

                ExposedSecretFinding? finding = Classify(path, root, length);

                if (finding != null)
                    findings.Add(finding);
            }
        }

        progress?.Report(seen);
        return findings;
    }
    #endregion

    #region Private Methods
    private ExposedSecretFinding? Classify(string path, string root, long length)
    {
        string name = Path.GetFileName(path);

        if (SecretPatterns.IsKeyOrCertificateFileName(name))
            return new ExposedSecretFinding(path, root, ExposedSecretKind.KeyOrCertificateFile, string.Empty, length);

        if (!IsTextCandidate(name))
            return null;

        string? text = source.ReadText(path, root, TextLimit);

        if (text == null)
            return null;

        if (SecretPatterns.ContainsPrivateKeyHeader(text))
            return new ExposedSecretFinding(path, root, ExposedSecretKind.PrivateKeyInText, string.Empty, length, SecretPatterns.PrivateKeyHeaderLine(text));

        (string Kind, int Line)? token = SecretPatterns.FindToken(text);
        return token == null ? null : new ExposedSecretFinding(path, root, ExposedSecretKind.Token, token.Value.Kind, length, token.Value.Line);
    }
    #endregion

    #region Static Methods
    public static bool IsTextCandidate(string fileName)
    {
        return textFileNames.Contains(fileName, StringComparer.OrdinalIgnoreCase)
            || fileName.StartsWith(".env", StringComparison.OrdinalIgnoreCase)
            || textExtensions.Contains(Path.GetExtension(fileName), StringComparer.OrdinalIgnoreCase);
    }
    #endregion
}
