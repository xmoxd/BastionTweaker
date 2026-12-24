namespace Bastion.Vault.Enums;

/// <summary>
/// How a generated token's random bytes are written out.
/// </summary>
public enum TokenFormat
{
    Hex,
    Base64Url,
    LettersAndDigits
}
