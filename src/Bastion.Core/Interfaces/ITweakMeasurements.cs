using Bastion.Core.Models;

namespace Bastion.Core.Interfaces;

/// <summary>
/// Values a tweak fills in when it is applied, named in braces in the catalog.
/// </summary>
public interface ITweakMeasurements
{
    /// <summary>
    /// The value for a name such as systemDrive or pageFileMegabytes; null when unknown.
    /// </summary>
    public string? Resolve(string name);

    public PageFileMeasurement? MeasurePageFile();

    /// <summary>
    /// About how many bytes a reduced hibernation file frees: half the full file, which is
    /// what Windows' reduced type keeps. Null when there is no hibernation file.
    /// </summary>
    public long? MeasureHibernationSaving();
}
