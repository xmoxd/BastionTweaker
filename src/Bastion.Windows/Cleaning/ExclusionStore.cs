using Bastion.Core.Enums;
using Bastion.Core.Interfaces;
using Bastion.Core.Models;
using Bastion.Core.Services;
using Bastion.Windows.Serialization;

namespace Bastion.Windows.Cleaning;

/// <summary>
/// Keeps the exclusion list of full paths in settings\exclusions.json of Bastion's data
/// folder. Outside the app, a list that cannot be read is an error, not an empty list:
/// ignoring it would let a plan include paths the user excluded. In the app it is set
/// aside, the list starts empty, the person is told, and automatic cleaning is turned off.
/// </summary>
public sealed class ExclusionStore : IExclusionStore
{
    #region Constants
    private const string FolderName = "settings";
    private const string FileName = "exclusions.json";
    #endregion

    #region Fields
    private readonly IAppDataFolder appData;
    private readonly IDataResetLog resets;
    private readonly ISettingsStore settingsStore;
    #endregion

    public ExclusionStore(IAppDataFolder appData, IDataResetLog resets, ISettingsStore settingsStore)
    {
        this.appData = appData;
        this.resets = resets;
        this.settingsStore = settingsStore;
    }

    #region Public Methods
    public IReadOnlyList<string> Load()
    {
        int resetCount = resets.Resets.Count;
        List<string>? paths = DataFiles.Read(GetPath(), WindowsDataFormats.Exclusions, resets);

        // The list keeps folders out of cleaning. When it had to be reset, automatic
        // cleaning stops until the person has looked at it again.
        if (resets.Resets.Count > resetCount && resets.Resets.Skip(resetCount).Any(reset => reset.Kind == DataKind.Exclusions))
        {
            AppSettings settings = settingsStore.Load();

            if (settings.CleanSafeItemsAutomatically)
                settingsStore.Save(settings with { CleanSafeItemsAutomatically = false });
        }

        return new ExclusionList(paths ?? []).Paths;
    }

    public bool Add(string path)
    {
        string fullPath = StoragePath.Normalize(path);
        List<string> paths = Load().ToList();

        if (paths.Contains(fullPath, StringComparer.OrdinalIgnoreCase))
            return false;

        paths.Add(fullPath);
        Save(paths);
        return true;
    }

    public bool Remove(string path)
    {
        string fullPath = StoragePath.Normalize(path);
        List<string> paths = Load().ToList();
        int removed = paths.RemoveAll(existing => string.Equals(existing, fullPath, StringComparison.OrdinalIgnoreCase));

        if (removed == 0)
            return false;

        Save(paths);
        return true;
    }
    #endregion

    #region Private Methods
    private string GetPath()
    {
        return Path.Join(appData.GetFolder(FolderName), FileName);
    }

    private void Save(List<string> paths)
    {
        DataFiles.Write(GetPath(), WindowsDataFormats.Exclusions, paths);
    }
    #endregion
}
