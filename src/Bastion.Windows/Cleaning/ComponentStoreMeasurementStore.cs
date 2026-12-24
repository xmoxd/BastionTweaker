using Bastion.Core.Interfaces;
using Bastion.Core.Models;
using Bastion.Windows.Serialization;

namespace Bastion.Windows.Cleaning;

/// <summary>
/// Keeps the last component store measurement as one JSON file in the "component-store"
/// folder of Bastion's data folder. A new measurement replaces it; nothing else removes it.
/// </summary>
public sealed class ComponentStoreMeasurementStore : IComponentStoreMeasurementStore
{
    #region Constants
    private const string FolderName = "component-store";
    private const string FileName = "measurement.json";
    #endregion

    #region Fields
    private readonly IAppDataFolder appData;
    private readonly IDataResetLog resets;
    #endregion

    public ComponentStoreMeasurementStore(IAppDataFolder appData, IDataResetLog resets)
    {
        this.appData = appData;
        this.resets = resets;
    }

    #region Public Methods
    public ComponentStoreMeasurement? Load()
    {
        return DataFiles.Read(GetPath(), WindowsDataFormats.ComponentStore, resets);
    }

    public void Save(ComponentStoreMeasurement measurement)
    {
        DataFiles.Write(GetPath(), WindowsDataFormats.ComponentStore, measurement);
    }
    #endregion

    #region Private Methods
    private string GetPath()
    {
        return Path.Join(appData.GetFolder(FolderName), FileName);
    }
    #endregion
}
