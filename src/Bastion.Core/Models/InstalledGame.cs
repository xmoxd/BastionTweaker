namespace Bastion.Core.Models;

/// <summary>
/// A game a launcher or the registry says is installed.
/// </summary>
public sealed class InstalledGame
{
    #region Properties
    public required string Name { get; init; }

    /// <summary>
    /// Full path of the install folder.
    /// </summary>
    public required string InstallPath { get; init; }

    /// <summary>
    /// Where the install was found, such as "Steam" or the publisher name.
    /// </summary>
    public required string Source { get; init; }
    #endregion
}
