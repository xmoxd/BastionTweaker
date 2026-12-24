using Bastion.Core.Models;

namespace Bastion.Core.Interfaces;

/// <summary>
/// Keeps the last component store measurement between runs of the app.
/// </summary>
public interface IComponentStoreMeasurementStore
{
    /// <summary>
    /// The last measurement, or null when there is none or it cannot be read.
    /// </summary>
    public ComponentStoreMeasurement? Load();

    /// <summary>
    /// Replaces the kept measurement.
    /// </summary>
    public void Save(ComponentStoreMeasurement measurement);
}
