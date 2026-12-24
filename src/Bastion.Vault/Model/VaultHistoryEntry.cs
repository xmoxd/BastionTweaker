namespace Bastion.Vault.Model;

/// <summary>
/// An earlier value of a field, kept when it was changed.
/// </summary>
public sealed class VaultHistoryEntry : IDisposable
{
    #region Properties
    public DateTimeOffset ChangedAt { get; }

    public string FieldName { get; }

    public SecretText Value { get; }
    #endregion

    public VaultHistoryEntry(DateTimeOffset changedAt, string fieldName, SecretText value)
    {
        ChangedAt = changedAt;
        FieldName = fieldName;
        Value = value;
    }

    #region Public Methods
    public void Dispose()
    {
        Value.Dispose();
    }
    #endregion
}
