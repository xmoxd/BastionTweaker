using Bastion.Core.Models;

namespace Bastion.Core.Interfaces;

/// <summary>
/// Lists the installed services with their start type, state and dependencies.
/// </summary>
public interface IServiceSource
{
    public IReadOnlyList<ServiceInfo> ReadAll();
}
