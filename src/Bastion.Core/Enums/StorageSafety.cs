namespace Bastion.Core.Enums;

/// <summary>
/// How careful the user must be before acting on a finding.
/// </summary>
public enum StorageSafety
{
    /// <summary>
    /// The content is rebuilt or downloaded again on demand, so removing it costs only time.
    /// </summary>
    Safe,

    /// <summary>
    /// The content may still be wanted; the user should look before acting.
    /// </summary>
    Review,

    /// <summary>
    /// The content must never be cleaned by Bastion. A protected finding never allows
    /// deleting or moving anything.
    /// </summary>
    Protected
}
