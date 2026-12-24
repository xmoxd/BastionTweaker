using Bastion.Core.Models;

namespace Bastion.Core.Interfaces;

/// <summary>
/// Keeps every change made to a service.
/// </summary>
public interface IServiceJournal
{
    public void Write(ServiceChange change);

    /// <summary>
    /// Every change, oldest first.
    /// </summary>
    public IReadOnlyList<ServiceChange> ReadAll();
}
