namespace Bastion.Vault.Model;

/// <summary>
/// A kept earlier version of the vault file.
/// </summary>
public sealed record VaultBackupFile(string Name, DateTimeOffset SavedAt, long Length);
