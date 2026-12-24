using Bastion.Core.Constants;
using Bastion.Core.Enums;
using Bastion.Core.Interfaces;
using Bastion.Core.Models;
using Bastion.Core.Services;

namespace Bastion.Windows.Storage.Detectors;

/// <summary>
/// Reports Android emulator devices and the system images in each Android SDK. A device
/// was last used when a file in its folder was last written, which happens whenever the
/// emulator runs it; a system image was last used when the latest device that boots from
/// it was. Images no device uses have no last-used date.
/// </summary>
public sealed class AndroidEmulatorDetector : IStorageDetector
{
    #region Constants
    private const string DeviceFolderPattern = "*.avd";
    private const string DevicePointerPattern = "*.ini";
    private const string DevicePathKey = "path";
    private const string DeviceConfigFileName = "config.ini";
    private const string SystemImageKey = "image.sysdir.1";
    private const string DisplayNameKey = "avd.ini.displayname";
    private const string SystemImagesFolderName = "system-images";
    private const string DeviceSuffix = ".avd";
    #endregion

    #region Fields
    private readonly FolderMeasurer measurer;
    #endregion

    #region Properties
    public StorageCategory Category
    {
        get
        {
            return StorageCategory.AndroidEmulator;
        }
    }
    #endregion

    public AndroidEmulatorDetector(FolderMeasurer measurer)
    {
        this.measurer = measurer;
    }

    #region Public Methods
    public async Task<StorageDetectorResult> DetectAsync(StorageLocations locations, IProgress<StorageStepProgress>? progress, CancellationToken cancellationToken)
    {
        List<StorageFinding> findings = [];
        Dictionary<string, List<DateTimeOffset?>> imageUse = new Dictionary<string, List<DateTimeOffset?>>(StringComparer.OrdinalIgnoreCase);

        foreach (string deviceFolder in FindDeviceFolders(locations.AndroidDeviceHomes))
        {
            FolderMeasurement measurement = await measurer.MeasureAsync(deviceFolder, cancellationToken);

            if (measurement.Node == null)
                continue;

            Dictionary<string, string> config = FolderListing.ReadKeyValues(Path.Join(deviceFolder, DeviceConfigFileName));
            string? systemImage = config.TryGetValue(SystemImageKey, out string? imageValue) ? NormalizeImageKey(imageValue) : null;
            string name = config.TryGetValue(DisplayNameKey, out string? displayName) ? displayName : Path.GetFileName(deviceFolder).Replace(DeviceSuffix, string.Empty, StringComparison.OrdinalIgnoreCase);

            if (systemImage != null)
            {
                if (!imageUse.TryGetValue(systemImage, out List<DateTimeOffset?>? uses))
                {
                    uses = [];
                    imageUse[systemImage] = uses;
                }

                uses.Add(measurement.Node.LastWriteTime);
            }

            IReadOnlyDictionary<string, string> facts = new StorageFacts().Add("name", name).Add("systemImage", systemImage).Build();
            findings.Add(CreateFinding(measurement, measurement.Node, StorageExplanationKeys.AndroidDevice, measurement.Node.LastWriteTime, facts));
        }

        foreach (string sdkRoot in locations.AndroidSdkRoots)
        {
            foreach (string imageFolder in FindSystemImageFolders(sdkRoot))
            {
                FolderMeasurement measurement = await measurer.MeasureAsync(imageFolder, cancellationToken);

                if (measurement.Node == null)
                    continue;

                string imageKey = NormalizeImageKey(Path.GetRelativePath(sdkRoot, imageFolder));
                List<DateTimeOffset?> uses = imageUse.TryGetValue(imageKey, out List<DateTimeOffset?>? found) ? found : [];
                DateTimeOffset? lastUsed = uses.Max();
                IReadOnlyDictionary<string, string> facts = new StorageFacts().Add("systemImage", imageKey).Add("deviceCount", uses.Count).Build();

                findings.Add(CreateFinding(measurement, measurement.Node, StorageExplanationKeys.AndroidSystemImage, lastUsed, facts));
            }
        }

        return new StorageDetectorResult { Findings = findings };
    }
    #endregion

    #region Private Methods
    private StorageFinding CreateFinding(FolderMeasurement measurement, DiskMapNode node, string explanationKey, DateTimeOffset? lastUsed, IReadOnlyDictionary<string, string> facts)
    {
        return new StorageFinding
        {
            Category = Category,
            Path = measurement.Path,
            SizeOnDisk = node.AllocatedSize,
            LogicalSize = node.LogicalSize,
            Safety = StorageSafety.Review,
            ExplanationKey = explanationKey,
            Action = StorageAction.Delete,
            LastUsed = lastUsed,
            UnreadableFolderCount = measurement.UnreadableFolderCount,
            Facts = facts
        };
    }
    #endregion

    #region Static Methods
    /// <summary>
    /// Finds device folders in each home, both the *.avd folders it holds and the folders
    /// its *.ini pointer files name, which may be elsewhere.
    /// </summary>
    private static List<string> FindDeviceFolders(IEnumerable<string> deviceHomes)
    {
        List<string> folders = [];

        foreach (string home in deviceHomes)
        {
            folders.AddRange(FolderListing.ListFolders(home, DeviceFolderPattern));

            foreach (string pointerFile in FolderListing.ListFiles(home, DevicePointerPattern))
            {
                if (FolderListing.ReadKeyValues(pointerFile).TryGetValue(DevicePathKey, out string? devicePath) && Directory.Exists(devicePath))
                    folders.Add(devicePath);
            }
        }

        return StoragePath.DistinctPaths(folders);
    }

    /// <summary>
    /// Lists system-images\&lt;api level&gt;\&lt;tag&gt;\&lt;abi&gt; folders.
    /// </summary>
    private static IEnumerable<string> FindSystemImageFolders(string sdkRoot)
    {
        return FolderListing.ListFolders(Path.Join(sdkRoot, SystemImagesFolderName), "*")
            .SelectMany(apiFolder => FolderListing.ListFolders(apiFolder, "*"))
            .SelectMany(tagFolder => FolderListing.ListFolders(tagFolder, "*"));
    }

    private static string NormalizeImageKey(string imagePath)
    {
        return imagePath.Replace('/', '\\').Trim('\\').ToLowerInvariant();
    }
    #endregion
}
