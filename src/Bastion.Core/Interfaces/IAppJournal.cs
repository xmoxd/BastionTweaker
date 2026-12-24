using Bastion.Core.Models;

namespace Bastion.Core.Interfaces;

/// <summary>
/// Keeps every app Bastion uninstalled.
/// </summary>
public interface IAppJournal
{
    public void Write(AppChange change);

    /// <summary>
    /// Every uninstall, oldest first.
    /// </summary>
    public IReadOnlyList<AppChange> ReadAll();
}
