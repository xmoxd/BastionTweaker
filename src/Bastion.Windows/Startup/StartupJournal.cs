using Bastion.Core.Interfaces;
using Bastion.Core.Models;
using Bastion.Windows.Serialization;

namespace Bastion.Windows.Startup;

/// <summary>
/// Keeps each startup change as its own JSON file in journal\startup under Bastion's
/// local app data folder.
/// </summary>
public sealed class StartupJournal : IStartupJournal
{
    #region Constants
    private const string FolderName = @"journal\startup";
    #endregion

    #region Fields
    private readonly JsonFileJournal<StartupChange> files;
    #endregion

    public StartupJournal(IAppDataFolder appData, IDataResetLog resets)
    {
        files = new JsonFileJournal<StartupChange>(appData, resets, FolderName, WindowsDataFormats.StartupChange, change => change.ChangedAt);
    }

    #region Public Methods
    public void Write(StartupChange change)
    {
        files.Write(change, change.Id);
    }

    public IReadOnlyList<StartupChange> ReadAll()
    {
        return files.ReadAll();
    }
    #endregion
}
