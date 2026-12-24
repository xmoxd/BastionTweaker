using Bastion.Core.Models;

namespace Bastion.Core.Interfaces;

/// <summary>
/// Keeps every change made to a startup entry.
/// </summary>
public interface IStartupJournal
{
    public void Write(StartupChange change);

    /// <summary>
    /// Every change, oldest first.
    /// </summary>
    public IReadOnlyList<StartupChange> ReadAll();
}
