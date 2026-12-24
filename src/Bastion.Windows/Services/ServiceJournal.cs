using Bastion.Core.Interfaces;
using Bastion.Core.Models;
using Bastion.Windows.Serialization;

namespace Bastion.Windows.Services;

/// <summary>
/// Keeps each service change as its own JSON file in journal\services under Bastion's
/// local app data folder.
/// </summary>
public sealed class ServiceJournal : IServiceJournal
{
    #region Constants
    private const string FolderName = @"journal\services";
    #endregion

    #region Fields
    private readonly JsonFileJournal<ServiceChange> files;
    #endregion

    public ServiceJournal(IAppDataFolder appData, IDataResetLog resets)
    {
        files = new JsonFileJournal<ServiceChange>(appData, resets, FolderName, WindowsDataFormats.ServiceChange, change => change.ChangedAt);
    }

    #region Public Methods
    public void Write(ServiceChange change)
    {
        files.Write(change, change.Id);
    }

    public IReadOnlyList<ServiceChange> ReadAll()
    {
        return files.ReadAll();
    }
    #endregion
}
