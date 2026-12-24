using Bastion.Core.Interfaces;
using Bastion.Core.Models;
using Bastion.Windows.Serialization;

namespace Bastion.Windows.AutoScan;

/// <summary>
/// Keeps the last automatic scan's summary in auto-scan\last.json in trusted storage.
/// The elevated scan writes it; the notification, which runs with the user's own rights,
/// only reads it.
/// </summary>
public sealed class AutoScanSummaryStore : IAutoScanSummaryStore
{
    #region Constants
    private const string FolderName = "auto-scan";
    private const string FileName = "last.json";
    #endregion

    #region Fields
    private readonly IAppDataFolder appData;
    private readonly IDataResetLog resets;
    #endregion

    public AutoScanSummaryStore(IAppDataFolder appData, IDataResetLog resets)
    {
        this.appData = appData;
        this.resets = resets;
    }

    #region Public Methods
    public AutoScanSummary? Load()
    {
        return DataFiles.Read(Path.Join(appData.GetFolder(FolderName), FileName), WindowsDataFormats.AutoScanSummary, resets);
    }

    public void Save(AutoScanSummary summary)
    {
        DataFiles.Write(Path.Join(appData.GetFolder(FolderName), FileName), WindowsDataFormats.AutoScanSummary, summary);
    }
    #endregion
}
