using Bastion.Core.Interfaces;
using Bastion.Core.Models;
using Bastion.Windows.Serialization;

namespace Bastion.Windows.Apps;

/// <summary>
/// Keeps each uninstall as its own JSON file in journal\apps under Bastion's local app
/// data folder.
/// </summary>
public sealed class AppJournal : IAppJournal
{
    #region Constants
    private const string FolderName = @"journal\apps";
    #endregion

    #region Fields
    private readonly JsonFileJournal<AppChange> files;
    #endregion

    public AppJournal(IAppDataFolder appData, IDataResetLog resets)
    {
        files = new JsonFileJournal<AppChange>(appData, resets, FolderName, WindowsDataFormats.AppChange, change => change.RemovedAt);
    }

    #region Public Methods
    public void Write(AppChange change)
    {
        files.Write(change, change.Id);
    }

    public IReadOnlyList<AppChange> ReadAll()
    {
        return files.ReadAll();
    }
    #endregion
}
