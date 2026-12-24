namespace Bastion.Vault.Enums;

/// <summary>
/// How a field is shown: plain text, a secret masked until "Show", a link, a date or
/// several lines of text.
/// </summary>
public enum VaultFieldKind : byte
{
    Text = 0,
    Secret = 1,
    Url = 2,
    Date = 3,
    Multiline = 4
}
