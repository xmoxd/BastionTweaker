namespace Bastion.Vault.Model;

/// <summary>
/// A file kept with an item. Its contents are in their own encrypted file, named by
/// <see cref="Id"/>; a changed file gets a new id, so a backup's attachments never change.
/// </summary>
public sealed record VaultAttachment(Guid Id, string FileName, long Length);
