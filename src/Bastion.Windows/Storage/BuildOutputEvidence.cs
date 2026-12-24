namespace Bastion.Windows.Storage;

/// <summary>
/// Decides whether a bin or obj folder is proven build output. A restore leaves
/// project.assets.json or a *.nuget.g.props file in obj, or in a folder directly inside
/// obj (obj\&lt;name&gt;\, as some project layouts arrange it), so an obj folder holding one
/// there counts, and a bin folder counts only when such an obj folder sits beside it.
/// Nothing deeper counts. An obj folder or subfolder that is a link proves nothing, and an
/// unreadable one proves nothing.
/// </summary>
public static class BuildOutputEvidence
{
    #region Constants
    private const string BinFolderName = "bin";
    private const string ObjFolderName = "obj";
    private const string AssetsFileName = "project.assets.json";
    private const string NuGetPropsSuffix = ".nuget.g.props";
    #endregion

    #region Static Methods
    /// <summary>
    /// True when the folder is an obj folder holding restore files, or a bin folder with
    /// such an obj folder beside it.
    /// </summary>
    public static bool IsVerified(string outputFolder)
    {
        string name = Path.GetFileName(Path.TrimEndingDirectorySeparator(outputFolder));

        if (string.Equals(name, ObjFolderName, StringComparison.OrdinalIgnoreCase))
            return HasRestoreFiles(outputFolder);

        if (!string.Equals(name, BinFolderName, StringComparison.OrdinalIgnoreCase))
            return false;

        string? projectFolder = Path.GetDirectoryName(Path.TrimEndingDirectorySeparator(outputFolder));
        return projectFolder != null && HasRestoreFiles(Path.Join(projectFolder, ObjFolderName));
    }

    /// <summary>
    /// True when the obj folder, or a folder directly inside it, holds project.assets.json
    /// or a *.nuget.g.props file. Links are not followed at either level.
    /// </summary>
    public static bool HasRestoreFiles(string objFolder)
    {
        if (!IsRealFolder(objFolder))
            return false;

        if (HoldsRestoreFile(objFolder))
            return true;

        try
        {
            return Directory.EnumerateDirectories(objFolder).Where(IsRealFolder).Any(HoldsRestoreFile);
        }
        catch (IOException)
        {
            return false;
        }
        catch (UnauthorizedAccessException)
        {
            return false;
        }
    }

    private static bool HoldsRestoreFile(string folder)
    {
        try
        {
            return Directory.EnumerateFiles(folder).Select(Path.GetFileName).Any(IsRestoreFile);
        }
        catch (IOException)
        {
            return false;
        }
        catch (UnauthorizedAccessException)
        {
            return false;
        }
    }

    private static bool IsRealFolder(string folder)
    {
        try
        {
            FileAttributes attributes = File.GetAttributes(folder);
            return (attributes & FileAttributes.Directory) != 0 && (attributes & FileAttributes.ReparsePoint) == 0;
        }
        catch (IOException)
        {
            return false;
        }
        catch (UnauthorizedAccessException)
        {
            return false;
        }
    }

    private static bool IsRestoreFile(string? fileName)
    {
        if (fileName == null)
            return false;

        return string.Equals(fileName, AssetsFileName, StringComparison.OrdinalIgnoreCase) || fileName.EndsWith(NuGetPropsSuffix, StringComparison.OrdinalIgnoreCase);
    }
    #endregion
}
