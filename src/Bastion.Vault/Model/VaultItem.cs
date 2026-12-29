using Bastion.Vault.Enums;

namespace Bastion.Vault.Model;

/// <summary>
/// An item opened from the vault: its fields, notes, files and the earlier values of its
/// fields. Disposing it zeroes every value it holds.
/// </summary>
public sealed class VaultItem : IDisposable
{
    #region Properties
    public Guid Id { get; set; }

    public VaultItemType Type { get; set; }

    public string Title { get; set; } = string.Empty;

    public List<string> Tags { get; } = [];

    public bool Favourite { get; set; }

    /// <summary>
    /// The folder the item is in, as a path such as "Work/Clients"; empty for none.
    /// </summary>
    public string Folder { get; set; } = string.Empty;

    public DateTimeOffset CreatedAt { get; set; }

    public DateTimeOffset UpdatedAt { get; set; }

    /// <summary>
    /// When the token or certificate stops working, if it does.
    /// </summary>
    public DateTimeOffset? ExpiresAt { get; set; }

    public List<VaultField> Fields { get; } = [];

    public SecretText Notes { get; set; } = SecretText.Empty();

    public List<VaultAttachment> Attachments { get; } = [];

    public List<VaultHistoryEntry> History { get; } = [];
    #endregion

    #region Public Methods
    public VaultField? Field(string name)
    {
        return Fields.FirstOrDefault(field => string.Equals(field.Name, name, StringComparison.Ordinal));
    }

    /// <summary>
    /// Sets a field, adding it when missing. A changed value keeps the old one in history.
    /// </summary>
    public void SetField(string name, VaultFieldKind kind, SecretText value, DateTimeOffset now)
    {
        VaultField? existing = Field(name);

        if (existing == null)
        {
            Fields.Add(new VaultField(name, kind, value));
            return;
        }

        existing.Kind = kind;

        if (existing.Value.ContentEquals(value))
        {
            value.Dispose();
            return;
        }

        if (existing.Value.IsEmpty)
        {
            existing.Value.Dispose();
        }
        else
        {
            History.Insert(0, new VaultHistoryEntry(now, name, existing.Value));
        }

        existing.Value = value;

        while (History.Count > Format.VaultLimits.MaximumHistoryCount)
        {
            History[^1].Dispose();
            History.RemoveAt(History.Count - 1);
        }
    }

    public void Dispose()
    {
        foreach (VaultField field in Fields)
            field.Dispose();

        foreach (VaultHistoryEntry entry in History)
            entry.Dispose();

        Notes.Dispose();
    }
    #endregion
}
