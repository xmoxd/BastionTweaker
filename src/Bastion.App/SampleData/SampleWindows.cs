using Bastion.Core.Interfaces;
using Bastion.Core.Models;

namespace Bastion.App.SampleData;

/// <summary>
/// The fictional PC's Windows: Windows 11 Pro, a signed-in user named alex, the page
/// file and hibernation file, power settings and the features and tasks tweaks read.
/// Changes stay in memory.
/// </summary>
public sealed class SampleWindows : IWindowsVersionSource, IDesktopUser, ISystemFileSettings, IPowerSettings, IOptionalFeatures, IScheduledTaskService
{
    #region Constants
    private const long Megabyte = 1L << 20;
    private const string DesktopSid = "S-1-5-21-1004336348-1177238915-682003330-1001";
    private const int WindowsBuild = 26100;
    #endregion

    #region Fields
    private readonly Lock gate = new Lock();
    private string hibernationFileType = "full";
    #endregion

    #region Public Methods
    public WindowsVersion Read()
    {
        return new WindowsVersion(WindowsBuild, "Professional");
    }

    public DesktopAccount? Find()
    {
        return new DesktopAccount(DesktopSid, "alex", @"C:\Users\alex\AppData\Roaming\Microsoft\Windows\Start Menu\Programs\Startup");
    }

    public IReadOnlyList<PageFileUsage> GetPageFiles()
    {
        return [new PageFileUsage { Path = @"C:\pagefile.sys", AllocatedSize = 12_288 * Megabyte, CurrentUsage = 1_843 * Megabyte, PeakUsage = 5_734 * Megabyte }];
    }

    public HibernationSettings GetHibernationSettings()
    {
        return new HibernationSettings { HibernationEnabled = true, FastStartupEnabled = true, FileSize = 13_107 * Megabyte };
    }

    public bool IsHibernationEnabled()
    {
        return true;
    }

    public bool IsHibernationAvailable()
    {
        return true;
    }

    public string? ReadHibernationFileType()
    {
        lock (gate)
        {
            return hibernationFileType;
        }
    }

    public void SetHibernationFileType(string type)
    {
        lock (gate)
        {
            hibernationFileType = type;
        }
    }

    public bool? IsEnabled(string featureName)
    {
        return null;
    }

    public void SetEnabled(string featureName, bool enabled)
    {
    }

    public IReadOnlyList<ScheduledTaskInfo> GetTasks()
    {
        return [];
    }

    public bool? IsTaskEnabled(string taskPath)
    {
        return null;
    }
    #endregion

    #region Interface Implementations
    void IScheduledTaskService.SetEnabled(string taskPath, bool enabled)
    {
    }
    #endregion
}
