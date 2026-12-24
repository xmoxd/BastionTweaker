namespace Bastion.Presentation.Enums;

/// <summary>
/// How close a vault item is to its expiry date: expired (red), within 7 days (amber),
/// within 30 days (blue), or not soon.
/// </summary>
public enum ExpiryBadge
{
    None,
    Within30Days,
    Within7Days,
    Expired
}
