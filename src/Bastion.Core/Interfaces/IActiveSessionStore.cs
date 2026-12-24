using Bastion.Core.Models;

namespace Bastion.Core.Interfaces;

/// <summary>
/// Keeps the running session's record in protected storage.
/// </summary>
public interface IActiveSessionStore
{
    public ActiveSession? Read();

    public void Write(ActiveSession session);

    public void Clear();
}
