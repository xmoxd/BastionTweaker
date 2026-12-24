using Bastion.Core.Interfaces;
using Bastion.Core.Models;
using Bastion.Windows.Serialization;

namespace Bastion.Windows.Unlock;

/// <summary>
/// Keeps each Unlock action as its own JSON file in journal\unlock under Bastion's trusted
/// data folder.
/// </summary>
public sealed class UnlockJournal : IUnlockJournal
{
    #region Constants
    private const string FolderName = @"journal\unlock";
    #endregion

    #region Fields
    private readonly JsonFileJournal<UnlockChange> files;
    #endregion

    public UnlockJournal(IAppDataFolder appData, IDataResetLog resets)
    {
        files = new JsonFileJournal<UnlockChange>(appData, resets, FolderName, WindowsDataFormats.UnlockChange, change => change.ChangedAt);
    }

    #region Public Methods
    public void Write(UnlockChange change)
    {
        files.Write(change, change.Id);
    }

    public IReadOnlyList<UnlockChange> ReadAll()
    {
        return files.ReadAll();
    }
    #endregion
}
