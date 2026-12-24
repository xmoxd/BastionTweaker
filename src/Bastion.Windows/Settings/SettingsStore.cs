using Bastion.Core.Interfaces;
using Bastion.Core.Models;
using Bastion.Core.Services;
using Bastion.Windows.Serialization;

namespace Bastion.Windows.Settings;

/// <summary>
/// Keeps the app's settings in settings\app.json under Bastion's local app data folder.
/// A missing file gives the defaults. A file from an earlier version is brought up to date,
/// and one that cannot be read is set aside and the defaults are used, so a damaged file
/// never stops the app.
/// </summary>
public sealed class SettingsStore : ISettingsStore
{
    #region Constants
    public const string FolderName = "settings";
    public const string FileName = "app.json";
    #endregion

    #region Fields
    private readonly IAppDataFolder appData;
    private readonly IDataResetLog resets;
    #endregion

    public SettingsStore(IAppDataFolder appData, IDataResetLog resets)
    {
        this.appData = appData;
        this.resets = resets;
    }

    #region Public Methods
    public AppSettings Load()
    {
        return DataFiles.Read(GetPath(), WindowsDataFormats.Settings, resets) ?? new AppSettings();
    }

    public void Save(AppSettings settings)
    {
        AppSettings normalized = settings with { BuildFolders = settings.BuildFolders.Select(StoragePath.Normalize).Distinct(StringComparer.OrdinalIgnoreCase).ToList() };
        DataFiles.Write(GetPath(), WindowsDataFormats.Settings, normalized);
    }
    #endregion

    #region Private Methods
    private string GetPath()
    {
        return Path.Join(appData.GetFolder(FolderName), FileName);
    }
    #endregion
}
