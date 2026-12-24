using System.Globalization;
using Bastion.Core.Persistence;
using Bastion.Core.Interfaces;

namespace Bastion.Windows.Serialization;

/// <summary>
/// Keeps each journaled change as its own JSON file in a folder under Bastion's local app
/// data folder, named by its time and id, and written through a temporary file so a
/// record is whole or absent. A record that cannot be read is set aside (see
/// <see cref="DataFiles"/>) and left out.
/// </summary>
internal sealed class JsonFileJournal<T> where T : class
{
    #region Constants
    private const string FilePattern = "*.json";
    private const string TimeFormat = "yyyyMMdd'T'HHmmssfffffff'Z'";
    #endregion

    #region Fields
    private readonly IAppDataFolder appData;
    private readonly IDataResetLog resets;
    private readonly string folderName;
    private readonly DataFormat<T> format;
    private readonly Func<T, DateTimeOffset> timeOf;
    #endregion

    public JsonFileJournal(IAppDataFolder appData, IDataResetLog resets, string folderName, DataFormat<T> format, Func<T, DateTimeOffset> timeOf)
    {
        this.appData = appData;
        this.resets = resets;
        this.folderName = folderName;
        this.format = format;
        this.timeOf = timeOf;
    }

    #region Public Methods
    public void Write(T record, string id)
    {
        string fileName = $"{timeOf(record).UtcDateTime.ToString(TimeFormat, CultureInfo.InvariantCulture)}-{id}.json";
        string path = Path.Join(appData.GetFolder(folderName), fileName);
        DataFiles.Write(path, format, record);
    }

    /// <summary>
    /// Every readable record, oldest first.
    /// </summary>
    public IReadOnlyList<T> ReadAll()
    {
        return Directory.EnumerateFiles(appData.GetFolder(folderName), FilePattern)
            .Select(path => DataFiles.ReadRecord(path, format, resets))
            .OfType<T>()
            .OrderBy(timeOf)
            .ToList();
    }
    #endregion
}
