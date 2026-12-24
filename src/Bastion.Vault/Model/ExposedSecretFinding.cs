using Bastion.Vault.Enums;

namespace Bastion.Vault.Model;

/// <summary>
/// A file that holds or is a secret: where it is and what kind, never the value.
/// <see cref="TokenKind"/> names the token format for a text file, such as "GitHub token".
/// <see cref="Root"/> is the scanned folder it was found under.
/// </summary>
public sealed record ExposedSecretFinding(string Path, string Root, ExposedSecretKind Kind, string TokenKind, long Length, int Line = 0);
