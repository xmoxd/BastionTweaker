using Bastion.Core.Interfaces;
using Bastion.Core.Models;
using Bastion.Windows.Serialization;

namespace Bastion.Windows.Health;

/// <summary>
/// Keeps activity records as one JSON file each in the "journal\activity" folder of Bastion's
/// data folder, which only administrators and SYSTEM can change.
/// </summary>
public sealed class ActivityJournal : IActivityJournal
{
    #region Constants
    private const string FolderName = @"journal\activity";
    #endregion

    #region Fields
    private readonly JsonFileJournal<ActivityRecord> files;
    #endregion

    public ActivityJournal(IAppDataFolder appData, IDataResetLog resets)
    {
        files = new JsonFileJournal<ActivityRecord>(appData, resets, FolderName, WindowsDataFormats.Activity, record => record.At);
    }

    #region Public Methods
    public void Write(ActivityRecord record)
    {
        files.Write(record, record.Id);
    }

    public IReadOnlyList<ActivityRecord> ReadAll()
    {
        return files.ReadAll();
    }
    #endregion
}
