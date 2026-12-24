namespace Bastion.Core.Models;

/// <summary>
/// A game Bastion recognises: an install folder found in a launcher's library, or a game
/// program the person added.
/// </summary>
public sealed class RecognizedGame
{
    #region Properties
    public required string Name { get; init; }

    /// <summary>
    /// The install folder, or for a game the person added, the program's full path.
    /// </summary>
    public required string Path { get; init; }

    /// <summary>
    /// The launcher that installed it, such as "Steam", or empty for one the person added.
    /// </summary>
    public string Source { get; init; } = string.Empty;

    public bool IsAddedByUser { get; init; }
    #endregion
}
