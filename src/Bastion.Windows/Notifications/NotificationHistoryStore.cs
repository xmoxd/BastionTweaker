using Bastion.Core.Interfaces;
using Bastion.Core.Models;
using Bastion.Windows.Serialization;

namespace Bastion.Windows.Notifications;

/// <summary>
/// Keeps Notification history in notifications\history.json under Bastion's data folder.
/// A file that cannot be read is set aside and history starts empty.
/// </summary>
public sealed class NotificationHistoryStore : INotificationHistoryStore
{
    #region Constants
    private const string FolderName = "notifications";
    private const string FileName = "history.json";
    #endregion

    #region Fields
    private readonly IAppDataFolder appData;
    private readonly IDataResetLog resets;
    #endregion

    public NotificationHistoryStore(IAppDataFolder appData, IDataResetLog resets)
    {
        this.appData = appData;
        this.resets = resets;
    }

    #region Public Methods
    public IReadOnlyList<NotificationRecord> Load()
    {
        return DataFiles.Read(GetPath(), WindowsDataFormats.NotificationHistory, resets) ?? [];
    }

    public void Save(IReadOnlyList<NotificationRecord> records)
    {
        DataFiles.Write(GetPath(), WindowsDataFormats.NotificationHistory, records.ToList());
    }
    #endregion

    #region Private Methods
    private string GetPath()
    {
        return Path.Join(appData.GetFolder(FolderName), FileName);
    }
    #endregion
}
