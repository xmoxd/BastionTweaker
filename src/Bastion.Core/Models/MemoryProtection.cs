namespace Bastion.Core.Models;

/// <summary>
/// What freeing memory and the list of apps to close must leave alone: Bastion itself, the
/// app in front, Windows' own programs, security software and anti-cheat.
/// </summary>
public sealed class MemoryProtection
{
    #region Properties
    public required int OwnProcessId { get; init; }

    public required int SessionId { get; init; }

    public int ForegroundProcessId { get; init; }

    public required string WindowsFolder { get; init; }

    public required GamingCatalog Catalog { get; init; }

    public IReadOnlyList<string> AntivirusFolders { get; init; } = [];
    #endregion
}
