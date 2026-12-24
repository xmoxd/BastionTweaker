namespace Bastion.Windows.UserFiles;

/// <summary>
/// The Windows known folders the vault and its scan use.
/// </summary>
public static class KnownFolders
{
    #region Static Fields
    public static readonly Guid LocalAppData = new Guid("F1B32785-6FBA-4FCF-9D55-7B8E7F157091");
    public static readonly Guid Desktop = new Guid("B4BFCC3A-DB2C-424C-B029-7FE99A87C641");
    public static readonly Guid Documents = new Guid("FDD39AD0-238F-46AF-ADB4-6C85480369C7");
    public static readonly Guid Downloads = new Guid("374DE290-123F-4565-9164-39C4925E467B");
    #endregion
}
