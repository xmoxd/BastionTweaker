namespace Bastion.Windows.Storage;

/// <summary>
/// One entry of a folder listing as Windows returns it, before any interpretation.
/// </summary>
internal readonly record struct NativeDirectoryEntry(string Name, FileAttributes Attributes, long LogicalSize, long AllocatedSize, long CreationFileTime, long LastWriteFileTime, uint ReparseTag)
{
    #region Properties
    public bool IsDirectory
    {
        get
        {
            return (Attributes & FileAttributes.Directory) != 0;
        }
    }

    public bool IsReparsePoint
    {
        get
        {
            return (Attributes & FileAttributes.ReparsePoint) != 0;
        }
    }
    #endregion
}
