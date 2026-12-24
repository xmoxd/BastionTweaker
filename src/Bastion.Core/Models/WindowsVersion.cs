namespace Bastion.Core.Models;

/// <summary>
/// The running Windows build number and edition identifier (EditionID).
/// </summary>
public sealed record WindowsVersion(int Build, string Edition);
