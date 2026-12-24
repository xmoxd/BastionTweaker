using Bastion.Core.Interfaces;
using Bastion.Core.Models;
using Bastion.Windows.Serialization;

namespace Bastion.Windows.Tweaks;

/// <summary>
/// Keeps each tweak change as its own JSON file in journal\tweaks under Bastion's trusted
/// data folder.
/// </summary>
public sealed class TweakJournal : ITweakJournal
{
    #region Constants
    private const string FolderName = @"journal\tweaks";
    #endregion

    #region Fields
    private readonly JsonFileJournal<TweakChange> files;
    #endregion

    public TweakJournal(IAppDataFolder appData, IDataResetLog resets)
    {
        files = new JsonFileJournal<TweakChange>(appData, resets, FolderName, WindowsDataFormats.TweakChange, change => change.ChangedAt);
    }

    #region Public Methods
    public void Write(TweakChange change)
    {
        files.Write(change, change.Id);
    }

    public IReadOnlyList<TweakChange> ReadAll()
    {
        return files.ReadAll();
    }
    #endregion
}
