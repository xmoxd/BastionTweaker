using Bastion.Vault.Enums;

namespace Bastion.Vault.Model;

/// <summary>
/// One named value of an item: the standard ones each type has, and custom fields.
/// </summary>
public sealed class VaultField : IDisposable
{
    #region Properties
    public string Name { get; set; }

    public VaultFieldKind Kind { get; set; }

    public SecretText Value { get; set; }
    #endregion

    public VaultField(string name, VaultFieldKind kind, SecretText value)
    {
        Name = name;
        Kind = kind;
        Value = value;
    }

    #region Public Methods
    public void Dispose()
    {
        Value.Dispose();
    }
    #endregion
}
