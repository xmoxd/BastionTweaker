using Bastion.Core.Enums;
using Bastion.Core.Interfaces;
using Bastion.Core.Models;
using Bastion.Core.Services;
using Bastion.Windows.Cleaning;
using Bastion.Windows.Install;
using Bastion.Windows.Processes;

namespace Bastion.Windows.Unlock;

/// <summary>
/// The chosen path, resolved and deleted with the cleaner's <see cref="HandleDeleter"/>:
/// each entry opened by handle without following links, its final path checked to lie inside
/// the folder the path was chosen in, protected and excluded folders refused. Moving to the
/// Recycle Bin is done by the helper (Bastion.Agent --recycle) with the signed-in user's own
/// rights, never with Bastion's administrator rights.
/// </summary>
public sealed class WindowsUnlockFileSystem : IUnlockFileSystem
{
    #region Static Fields
    private static readonly TimeSpan recycleLimit = TimeSpan.FromMinutes(2);
    #endregion

    #region Fields
    private readonly IStorageLocationsProvider locationsProvider;
    private readonly IExclusionStore exclusions;
    private readonly IProcessRunner userRightsRunner;
    private readonly string helperPath;
    #endregion

    public WindowsUnlockFileSystem(IStorageLocationsProvider locationsProvider, IExclusionStore exclusions, IElevationService elevationService) : this(locationsProvider, exclusions, UserRightsProcessRunner.Create(elevationService), Path.Join(AppContext.BaseDirectory, InstallLocation.AgentFileName))
    {
    }

    /// <summary>
    /// A file system whose Recycle Bin moves run the given helper with the given runner. For tests.
    /// </summary>
    public WindowsUnlockFileSystem(IStorageLocationsProvider locationsProvider, IExclusionStore exclusions, IProcessRunner userRightsRunner, string helperPath)
    {
        this.locationsProvider = locationsProvider;
        this.exclusions = exclusions;
        this.userRightsRunner = userRightsRunner;
        this.helperPath = helperPath;
    }

    #region Public Methods
    public string? ResolveFinalPath(string path)
    {
        return FinalPath.TryResolve(path);
    }

    public bool IsFolder(string path)
    {
        return Directory.Exists(path);
    }

    public string? Delete(string path)
    {
        string fullPath = Path.GetFullPath(path);
        string? parent = Path.GetDirectoryName(fullPath);

        if (parent == null)
            return "It is the root of a drive.";

        string? resolvedParent = FinalPath.TryResolve(parent);

        if (resolvedParent == null)
            return "Its folder could not be opened.";

        StorageLocations locations = locationsProvider.GetLocations(new StorageScanRequest());
        HandleDeleter deleter = new HandleDeleter(new ProtectedStoragePolicy(locations).Folders, new ExclusionList(exclusions.Load()));
        List<CleanSkip> skipped = [];
        CleanDeletion deletion = deleter.Delete(new DeleteTarget { Path = fullPath, ResolvedRoot = resolvedParent }, CleanItemKind.CacheEntry, skipped);

        if (deletion.Removed && skipped.Count == 0)
            return null;

        return skipped.Count > 0 ? skipped[0].Detail ?? skipped[0].Reason.ToString() : "It could not be deleted.";
    }

    public async Task<RecycleResult> MoveToRecycleBinAsync(string path, CancellationToken cancellationToken)
    {
        ProcessResult result;

        try
        {
            result = await userRightsRunner.RunAsync(helperPath, [RecycleBinMove.Switch, Path.GetFullPath(path)], new Dictionary<string, string>(), null, recycleLimit, cancellationToken);
        }
        catch (UserRightsUnavailableException)
        {
            return RecycleResult.NoRights;
        }
        catch (Exception exception) when (exception is TimeoutException or System.ComponentModel.Win32Exception or IOException)
        {
            return RecycleResult.Failed;
        }

        return result.ExitCode switch
        {
            RecycleBinMove.ExitMoved => RecycleResult.Moved,
            RecycleBinMove.ExitNoRecycleBin => RecycleResult.NoRecycleBin,
            RecycleBinMove.ExitNoRights => RecycleResult.NoRights,
            _ => RecycleResult.Failed
        };
    }
    #endregion
}
