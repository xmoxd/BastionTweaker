namespace Bastion.Core.Interfaces;

/// <summary>
/// The power settings tweaks may change. Only the hibernation file type exists.
/// </summary>
public interface IPowerSettings
{
    public bool IsHibernationEnabled();

    /// <summary>
    /// True when Windows reports that this machine can hibernate and has a hibernation
    /// file. A virtual machine without hibernation support says no even when the
    /// registry setting is on.
    /// </summary>
    public bool IsHibernationAvailable();

    /// <summary>
    /// reduced or full; null when Windows does not say.
    /// </summary>
    public string? ReadHibernationFileType();

    public void SetHibernationFileType(string type);
}
