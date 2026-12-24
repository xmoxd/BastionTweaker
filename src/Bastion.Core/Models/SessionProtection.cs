namespace Bastion.Core.Models;

/// <summary>
/// What one game session must never touch.
/// </summary>
public sealed class SessionProtection
{
    #region Properties
    public required int OwnProcessId { get; init; }

    public required int GameSessionId { get; init; }

    public required string GameFolder { get; init; }

    public required HashSet<int> GameFamily { get; init; }

    public required GamingCatalog Catalog { get; init; }

    public IReadOnlyList<string> AntivirusFolders { get; init; } = [];

    public IReadOnlyList<string> NeverHoldBack { get; init; } = [];
    #endregion
}
