using Bastion.Core.Interfaces;
using Bastion.Core.Models;
using Bastion.Windows.Serialization;

namespace Bastion.Windows.Unlock;

/// <summary>
/// Paths queued for deletion at the next sign-in, in unlock\pending.json under Bastion's
/// trusted data folder, which only administrators can change.
/// </summary>
public sealed class PendingDeleteStore : IPendingDeleteStore
{
    #region Constants
    private const string FolderName = "unlock";
    private const string FileName = "pending.json";
    #endregion

    #region Fields
    private readonly IAppDataFolder appData;
    private readonly IDataResetLog resets;
    private readonly Lock gate = new Lock();
    #endregion

    public PendingDeleteStore(IAppDataFolder appData, IDataResetLog resets)
    {
        this.appData = appData;
        this.resets = resets;
    }

    #region Public Methods
    public IReadOnlyList<PendingDelete> ReadAll()
    {
        lock (gate)
        {
            return Load();
        }
    }

    public void Add(PendingDelete request)
    {
        lock (gate)
        {
            List<PendingDelete> pending = Load();
            pending.Add(request);
            Write(pending);
        }
    }

    public void Remove(string id)
    {
        lock (gate)
        {
            List<PendingDelete> pending = Load();

            if (pending.RemoveAll(entry => string.Equals(entry.Id, id, StringComparison.Ordinal)) > 0)
                Write(pending);
        }
    }
    #endregion

    #region Private Methods
    private List<PendingDelete> Load()
    {
        return DataFiles.Read(Path.Join(appData.GetFolder(FolderName), FileName), WindowsDataFormats.PendingDeletes, resets) ?? [];
    }

    private void Write(List<PendingDelete> pending)
    {
        DataFiles.Write(Path.Join(appData.GetFolder(FolderName), FileName), WindowsDataFormats.PendingDeletes, pending);
    }
    #endregion
}
