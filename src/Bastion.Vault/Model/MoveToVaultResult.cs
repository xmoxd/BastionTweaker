namespace Bastion.Vault.Model;

/// <summary>
/// What "Move to vault" did: the new item, and why the original could not be deleted
/// when it could not (null when it is gone). <see cref="RegenerateAdvised"/> is true when
/// the file held a token or private key as plain text, which should now be replaced.
/// </summary>
public sealed record MoveToVaultResult(VaultIndexEntry Entry, string? DeleteProblem, bool RegenerateAdvised);
