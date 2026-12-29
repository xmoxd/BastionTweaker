using Bastion.Vault.Enums;

namespace Bastion.Vault.Model;

/// <summary>
/// What unlocking decrypts for every item: enough to list, search and filter it and to
/// warn before it expires, never a secret. <see cref="Revision"/> and <see cref="Digest"/>
/// tie the entry to exactly one encrypted copy of the item, so an older copy put in its
/// place is noticed.
/// </summary>
public sealed record VaultIndexEntry
{
    public Guid Id { get; init; }

    public VaultItemType Type { get; init; }

    public string Title { get; init; } = string.Empty;

    /// <summary>
    /// The second line in the list: the user name, service or issuer.
    /// </summary>
    public string Subtitle { get; init; } = string.Empty;

    public IReadOnlyList<string> Tags { get; init; } = [];

    public bool Favourite { get; init; }

    /// <summary>
    /// The item's folder, as <see cref="VaultItem.Folder"/> holds it; empty for none.
    /// </summary>
    public string Folder { get; init; } = string.Empty;

    public DateTimeOffset CreatedAt { get; init; }

    public DateTimeOffset UpdatedAt { get; init; }

    public DateTimeOffset? ExpiresAt { get; init; }

    public uint Revision { get; init; }

    public string Digest { get; init; } = string.Empty;

    public IReadOnlyList<Guid> AttachmentIds { get; init; } = [];
}
