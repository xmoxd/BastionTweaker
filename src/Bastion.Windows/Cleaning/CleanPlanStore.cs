using Bastion.Core.Interfaces;
using Bastion.Core.Models;
using Bastion.Windows.Serialization;

namespace Bastion.Windows.Cleaning;

/// <summary>
/// Keeps clean plans as JSON files named by their identifier in the "plans" folder of
/// Bastion's data folder. Only well-formed identifiers are accepted, so a requested id
/// can never point outside that folder.
/// </summary>
public sealed class CleanPlanStore : ICleanPlanStore
{
    #region Constants
    private const string FolderName = "plans";
    private const string FileExtension = ".json";
    private const string FilePattern = "*.json";
    private const int IdLength = 32;
    #endregion

    #region Fields
    private readonly IAppDataFolder appData;
    private readonly IDataResetLog resets;
    #endregion

    public CleanPlanStore(IAppDataFolder appData, IDataResetLog resets)
    {
        this.appData = appData;
        this.resets = resets;
    }

    #region Public Methods
    public void Save(CleanPlan plan)
    {
        if (!IsValidId(plan.Id))
            throw new ArgumentException($"'{plan.Id}' is not a plan identifier.", nameof(plan));

        DataFiles.Write(GetPath(plan.Id), WindowsDataFormats.CleanPlan, plan);
    }

    public CleanPlan? Load(string id)
    {
        if (!IsValidId(id))
            return null;

        return DataFiles.ReadRecord(GetPath(id), WindowsDataFormats.CleanPlan, resets);
    }

    public CleanPlan? LoadLatest()
    {
        string folder = appData.GetFolder(FolderName);

        return Directory.EnumerateFiles(folder, FilePattern)
            .Where(path => IsValidId(Path.GetFileNameWithoutExtension(path)))
            .Select(path => DataFiles.ReadRecord(path, WindowsDataFormats.CleanPlan, resets))
            .OfType<CleanPlan>()
            .MaxBy(plan => plan.CreatedAt);
    }
    #endregion

    #region Private Methods
    private string GetPath(string id)
    {
        return Path.Join(appData.GetFolder(FolderName), id + FileExtension);
    }
    #endregion

    #region Static Methods
    public static bool IsValidId(string id)
    {
        return id.Length == IdLength && id.All(char.IsAsciiHexDigitLower);
    }
    #endregion
}
