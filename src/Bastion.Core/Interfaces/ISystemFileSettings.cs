using Bastion.Core.Models;

namespace Bastion.Core.Interfaces;

/// <summary>
/// Reads how the page file and the hibernation file are configured and used.
/// </summary>
public interface ISystemFileSettings
{
    public IReadOnlyList<PageFileUsage> GetPageFiles();

    public HibernationSettings GetHibernationSettings();
}
