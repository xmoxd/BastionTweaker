using Bastion.Core.Interfaces;
using Bastion.Core.Models;
using Bastion.Windows.Serialization;

namespace Bastion.Windows.Tweaks;

/// <summary>
/// The tweaks Bastion turned on and their previous values, in tweaks\applied.json under
/// Bastion's trusted data folder. A file that cannot be read counts as empty, so undo then
/// falls back to the catalog's defaults.
/// </summary>
public sealed class TweakStateStore : ITweakStateStore
{
    #region Constants
    private const string FolderName = "tweaks";
    private const string FileName = "applied.json";
    #endregion

    #region Fields
    private readonly IAppDataFolder appData;
    private readonly IDataResetLog resets;
    private readonly Lock gate = new Lock();
    #endregion

    public TweakStateStore(IAppDataFolder appData, IDataResetLog resets)
    {
        this.appData = appData;
        this.resets = resets;
    }

    #region Public Methods
    public IReadOnlyList<AppliedTweak> ReadAll()
    {
        lock (gate)
        {
            return Load();
        }
    }

    public void Save(AppliedTweak tweak)
    {
        lock (gate)
        {
            List<AppliedTweak> tweaks = Load().Where(existing => !string.Equals(existing.TweakId, tweak.TweakId, StringComparison.Ordinal)).ToList();
            tweaks.Add(tweak);
            Write(tweaks);
        }
    }

    public void Remove(string tweakId)
    {
        lock (gate)
        {
            List<AppliedTweak> tweaks = Load();

            if (tweaks.RemoveAll(existing => string.Equals(existing.TweakId, tweakId, StringComparison.Ordinal)) > 0)
                Write(tweaks);
        }
    }
    #endregion

    #region Private Methods
    private List<AppliedTweak> Load()
    {
        return DataFiles.Read(Path.Join(appData.GetFolder(FolderName), FileName), WindowsDataFormats.TweakState, resets) ?? [];
    }

    private void Write(List<AppliedTweak> tweaks)
    {
        DataFiles.Write(Path.Join(appData.GetFolder(FolderName), FileName), WindowsDataFormats.TweakState, tweaks);
    }
    #endregion
}
