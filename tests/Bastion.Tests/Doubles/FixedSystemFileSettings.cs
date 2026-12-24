using Bastion.Core.Interfaces;
using Bastion.Core.Models;

namespace Bastion.Tests.Doubles;

/// <summary>
/// Reports page files and hibernation settings chosen by a test.
/// </summary>
public sealed class FixedSystemFileSettings : ISystemFileSettings
{
    #region Fields
    private readonly IReadOnlyList<PageFileUsage> pageFiles;
    private readonly HibernationSettings hibernation;
    #endregion

    public FixedSystemFileSettings(IReadOnlyList<PageFileUsage> pageFiles, HibernationSettings hibernation)
    {
        this.pageFiles = pageFiles;
        this.hibernation = hibernation;
    }

    #region Public Methods
    public IReadOnlyList<PageFileUsage> GetPageFiles()
    {
        return pageFiles;
    }

    public HibernationSettings GetHibernationSettings()
    {
        return hibernation;
    }
    #endregion
}
