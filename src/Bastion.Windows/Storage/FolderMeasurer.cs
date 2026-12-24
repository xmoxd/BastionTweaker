using Bastion.Core.Interfaces;
using Bastion.Core.Models;
using Bastion.Core.Services;

namespace Bastion.Windows.Storage;

/// <summary>
/// Measures single folders with the disk map and tells the three outcomes apart:
/// missing (or a link, which is never followed), unreadable, and measured.
/// </summary>
public sealed class FolderMeasurer
{
    #region Fields
    private readonly IDiskMap diskMap;
    #endregion

    public FolderMeasurer(IDiskMap diskMap)
    {
        this.diskMap = diskMap;
    }

    #region Public Methods
    public async Task<FolderMeasurement> MeasureAsync(string folderPath, CancellationToken cancellationToken)
    {
        string path = StoragePath.Normalize(folderPath);
        FolderState state = GetState(path);

        if (state == FolderState.Missing)
            return new FolderMeasurement { Path = path };

        if (state == FolderState.Unreadable)
            return new FolderMeasurement { Path = path, Exists = true };

        DiskMapResult result = await diskMap.MapAsync(path, new DiskMapOptions(), null, cancellationToken);

        if (result.SkippedLinks.Any(link => string.Equals(link.Path, path, StringComparison.OrdinalIgnoreCase)))
            return new FolderMeasurement { Path = path };

        bool isRootReadable = !result.UnreadableFolders.Any(folder => string.Equals(folder.Path, path, StringComparison.OrdinalIgnoreCase));

        return new FolderMeasurement
        {
            Path = path,
            Exists = true,
            IsReadable = isRootReadable,
            Node = isRootReadable ? result.Root : null,
            UnreadableFolderCount = result.UnreadableFolders.Count
        };
    }
    #endregion

    #region Private Methods
    private static FolderState GetState(string path)
    {
        try
        {
            FileAttributes attributes = File.GetAttributes(path);
            return (attributes & FileAttributes.Directory) != 0 ? FolderState.Present : FolderState.Missing;
        }
        catch (FileNotFoundException)
        {
            return FolderState.Missing;
        }
        catch (DirectoryNotFoundException)
        {
            return FolderState.Missing;
        }
        catch (UnauthorizedAccessException)
        {
            return FolderState.Unreadable;
        }
        catch (IOException)
        {
            return FolderState.Unreadable;
        }
    }
    #endregion

    private enum FolderState
    {
        Missing,
        Unreadable,
        Present
    }
}
