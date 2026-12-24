using Bastion.Core.Models;

namespace Bastion.Core.Interfaces;

/// <summary>
/// The games Bastion recognises: launcher libraries plus the games the person added.
/// </summary>
public interface IGameLibrary
{
    public IReadOnlyList<RecognizedGame> GetGames(IReadOnlyList<string> addedGames);
}
