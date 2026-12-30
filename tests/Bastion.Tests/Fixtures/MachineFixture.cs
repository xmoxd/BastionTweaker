using Bastion.Core.Interfaces;
using Bastion.Core.Models;
using Bastion.Tests.Doubles;
using Bastion.Windows.Processes;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Bastion.Windows.Storage;
using Bastion.Windows.Storage.Detectors;
using Bastion.Windows.Storage.Sources;

namespace Bastion.Tests.Fixtures;

/// <summary>
/// A pretend system drive in a temporary folder with one example of everything the
/// storage detectors look for, plus the locations and test doubles that point the real
/// detectors at it. Paths are relative to the fixture root unless noted.
/// </summary>
public sealed class MachineFixture : IDisposable
{
    #region Constants
    public const string UserName = "alice";
    public const long SmallGameThreshold = 8 * 1024;
    public const long PageFileConfiguredSize = 64 * 1024;
    public const long PageFileUsage = 4096;
    public const long PageFilePeakUsage = 8192;
    #endregion

    #region Static Fields
    public static readonly DateTimeOffset DeviceLastUsed = new DateTimeOffset(2026, 11, 3, 9, 30, 0, TimeSpan.Zero);
    #endregion

    #region Fields
    private readonly TemporaryFolder folder = new TemporaryFolder();
    #endregion

    #region Properties
    /// <summary>
    /// The component cleanup every host built from this machine uses. The real DISM
    /// cleanup is never run by a test.
    /// </summary>
    public RecordingComponentStoreCleaner ComponentStoreCleaner { get; } = new RecordingComponentStoreCleaner();

    /// <summary>
    /// The Recycle Bin every host and detector built from this machine uses; empty unless a
    /// test fills it. The real one is never read or emptied by a test.
    /// </summary>
    public FakeRecycleBin RecycleBin { get; } = new FakeRecycleBin();

    /// <summary>
    /// The processes that count as running; none unless a test adds one.
    /// </summary>
    public FixedRunningProcesses RunningProcesses { get; } = new FixedRunningProcesses();

    /// <summary>
    /// Windows' Disk Cleanup handlers; the real cleanmgr is never run by a test.
    /// </summary>
    public RecordingWindowsCleanupRunner WindowsCleanupRunner { get; } = new RecordingWindowsCleanupRunner();

    /// <summary>
    /// Deleting at restart; no test ever schedules a real one.
    /// </summary>
    public RecordingRestartDeleter RestartDeleter { get; } = new RecordingRestartDeleter();

    public TemporaryFolder Folder
    {
        get
        {
            return folder;
        }
    }

    public StorageLocations Locations { get; }

    public string ProfilePath { get; }

    /// <summary>
    /// A folder outside every scanned location that junctions point at. It holds a
    /// 1 MiB file, so following a junction would show in any total.
    /// </summary>
    public string JunctionTarget { get; }
    #endregion

    public MachineFixture()
    {
        ProfilePath = folder.CreateFolder($@"Users\{UserName}");
        JunctionTarget = folder.CreateFolder("outside");
        folder.CreateFile(@"outside\big.bin", 1024 * 1024);

        CreateWindows();
        CreateProfile();
        CreateKits();
        CreateVirtualMachines();
        CreateGames();

        Locations = new StorageLocations
        {
            SystemDrive = folder.Root,
            WindowsDirectory = folder.PathOf("Windows"),
            ProgramFiles = folder.PathOf("Program Files"),
            ProgramFilesX86 = folder.PathOf("Program Files (x86)"),
            ProgramData = folder.PathOf("ProgramData"),
            CurrentUserProfilePath = ProfilePath,
            UserProfiles = [new UserProfileLocation { UserName = UserName, ProfilePath = ProfilePath, LocalAppDataPath = Path.Join(ProfilePath, @"AppData\Local") }],
            BuildRoots = [Path.Join(ProfilePath, "source")],
            DotNetRoots = [folder.PathOf(@"Program Files\dotnet")],
            WindowsKitsRoots = [folder.PathOf(@"Program Files (x86)\Windows Kits\10")],
            AndroidSdkRoots = [Path.Join(ProfilePath, @"AppData\Local\Android\Sdk")],
            AndroidDeviceHomes = [Path.Join(ProfilePath, @".android\avd")],
            SteamRoots = [folder.PathOf("Steam")],
            EpicManifestFolders = [folder.PathOf(@"ProgramData\Epic\EpicGamesLauncher\Data\Manifests")],
            XboxGamesRoots = [folder.PathOf("XboxGames")]
        };
    }

    #region Public Methods
    /// <summary>
    /// The real detectors, with test doubles for everything outside the file system.
    /// DISM answers with the recorded analysis unless another process runner is given.
    /// </summary>
    public List<IStorageDetector> CreateDetectors(IProcessRunner? dismRunner)
    {
        DiskMap diskMap = new DiskMap();
        FolderMeasurer measurer = new FolderMeasurer(diskMap);

        return
        [
            new NuGetCacheDetector(CreateNuGetLocator(), measurer),
            new BuildOutputDetector(diskMap, measurer, CreateGitRepository(new ProcessRunner())),
            new AndroidEmulatorDetector(measurer),
            new DeveloperKitDetector(measurer),
            new TemporaryFilesDetector(measurer),
            new WindowsTempDetector(measurer),
            new OtherUsersTempDetector(measurer),
            new ComponentStoreDetector(new DismComponentStoreAnalyzer(dismRunner ?? new RecordedProcessRunner(0, DismSamples.AnalyzeComponentStore))),
            new SystemFileDetector(CreateSystemFileSettings(), diskMap),
            new VirtualMachineDetector(CreateVirtualMachineInventory(), diskMap),
            new GameInstallDetector(MachineFixture.CreateGameSources(), measurer, SmallGameThreshold),
            new ProtectedFolderDetector(measurer),
            new WindowsUpdateLeftoversDetector(measurer),
            new DeliveryOptimizationDetector(measurer),
            new ErrorReportsDetector(measurer),
            new ThumbnailCacheDetector(diskMap),
            new RecycleBinDetector(RecycleBin),
            new BrowserCacheDetector(measurer, RunningProcesses)
        ];
    }

    /// <summary>
    /// Replaces every machine-specific service of the agent host with one that reads this
    /// fixture through the given locations.
    /// </summary>
    public void ReplaceAgentServices(IServiceCollection services, StorageLocations locations)
    {
        services.Replace(ServiceDescriptor.Singleton<IStorageLocationsProvider>(new FixedLocationsProvider(locations)));
        services.Replace(ServiceDescriptor.Singleton<INuGetLocator>(CreateNuGetLocator()));
        services.Replace(ServiceDescriptor.Singleton<IComponentStoreAnalyzer>(new DismComponentStoreAnalyzer(new RecordedProcessRunner(0, DismSamples.AnalyzeComponentStore))));
        services.Replace(ServiceDescriptor.Singleton<IComponentStoreCleaner>(ComponentStoreCleaner));
        services.Replace(ServiceDescriptor.Singleton<IRecycleBin>(RecycleBin));
        services.Replace(ServiceDescriptor.Singleton<IRunningProcesses>(RunningProcesses));
        services.Replace(ServiceDescriptor.Singleton<IWindowsCleanupRunner>(WindowsCleanupRunner));
        services.Replace(ServiceDescriptor.Singleton<IRestartDeleter>(RestartDeleter));
        services.Replace(ServiceDescriptor.Singleton<ISystemFileSettings>(CreateSystemFileSettings()));
        services.Replace(ServiceDescriptor.Singleton<IVirtualMachineInventory>(CreateVirtualMachineInventory()));
        services.RemoveAll<IInstalledGameSource>();

        foreach (IInstalledGameSource source in CreateGameSources())
        {
            services.AddSingleton(source);
        }
    }

    public FixedNuGetLocator CreateNuGetLocator()
    {
        return new FixedNuGetLocator(
        [
            new NuGetCacheLocation { Name = "global-packages", Path = Path.Join(ProfilePath, @".nuget\packages") },
            new NuGetCacheLocation { Name = "http-cache", Path = Path.Join(ProfilePath, @"AppData\Local\NuGet\v3-cache") },
            new NuGetCacheLocation { Name = "temp", Path = Path.Join(ProfilePath, @"AppData\Local\Temp\NuGetScratch-missing") }
        ]);
    }

    public FixedSystemFileSettings CreateSystemFileSettings()
    {
        PageFileUsage pageFile = new PageFileUsage { Path = folder.PathOf("pagefile.sys"), AllocatedSize = PageFileConfiguredSize, CurrentUsage = PageFileUsage, PeakUsage = PageFilePeakUsage };
        return new FixedSystemFileSettings([pageFile], new HibernationSettings { HibernationEnabled = false, FastStartupEnabled = true });
    }

    public FixedVirtualMachineInventory CreateVirtualMachineInventory()
    {
        string checkpointFile = folder.PathOf(@"Hyper-V\Lab\Virtual Hard Disks\Lab_6F1C2D3E.avhdx");
        DateTimeOffset checkpointTime = File.Exists(checkpointFile) ? new DateTimeOffset(File.GetCreationTimeUtc(checkpointFile), TimeSpan.Zero) : DateTimeOffset.UtcNow;
        VirtualCheckpointInfo checkpoint = new VirtualCheckpointInfo { MachineName = "Lab", Name = "Before update", CreatedAt = checkpointTime, DiskFolders = [Path.GetDirectoryName(checkpointFile)!] };
        return new FixedVirtualMachineInventory(new VirtualMachineInventory { SearchRoots = [folder.PathOf("Hyper-V"), folder.PathOf("VMware")], Checkpoints = [checkpoint] });
    }

    #endregion

    #region Private Methods
    private void CreateWindows()
    {
        folder.CreateFile(@"Windows\WinSxS\amd64_component_1\component.dll", 10_000);
        folder.CreateFile(@"Windows\Installer\1a2b3c.msi", 20_000);
        folder.CreateFile(@"Windows\Temp\setup.log", 3_000);
        folder.CreateFile(@"ProgramData\Package Cache\{0000-1111}\setup.exe", 15_000);
        folder.CreateFile("pagefile.sys", (int)PageFileConfiguredSize);
        folder.CreateFile("hiberfil.sys", 32 * 1024);
    }

    private void CreateProfile()
    {
        folder.CreateFile(@"Users\alice\AppData\Local\Temp\download.tmp", 4_000);
        folder.CreateJunction(@"Users\alice\AppData\Local\Temp\linked", JunctionTarget);
        folder.CreateFile(@"Users\alice\.nuget\packages\newtonsoft.json\13.0.3\lib\Newtonsoft.Json.dll", 50_000);
        folder.CreateFile(@"Users\alice\AppData\Local\NuGet\v3-cache\feed\index.json", 6_000);

        folder.WriteText(@"Users\alice\source\App\App.csproj", "<Project />");
        folder.CreateFile(@"Users\alice\source\App\bin\Debug\App.dll", 30_000);
        folder.CreateFile(@"Users\alice\source\App\obj\project.assets.json", 12_000);
        folder.WriteText(@"Users\alice\source\App\node_modules\tool\Tool.csproj", "<Project />");
        folder.CreateFile(@"Users\alice\source\App\node_modules\tool\bin\tool.dll", 1_000);
        folder.WriteText(@"Users\alice\source\Lib\Lib.csproj", "<Project />");
        folder.CreateFile(@"Users\alice\source\Lib\obj\project.assets.json", 9_000);
        folder.WriteText(@"Users\alice\source\Linked\Linked.csproj", "<Project />");
        folder.CreateJunction(@"Users\alice\source\Linked\bin", JunctionTarget);
        folder.CreateFile(@"Users\alice\source\NoProject\bin\stray.dll", 2_000);

        string deviceFolder = folder.CreateFolder(@"Users\alice\.android\avd\pixel.avd");
        folder.WriteText(@"Users\alice\.android\avd\pixel.avd\config.ini", "avd.ini.displayname=Pixel 8\nimage.sysdir.1=system-images\\android-34\\google_apis\\x86_64\\\n");
        string userData = folder.CreateFile(@"Users\alice\.android\avd\pixel.avd\userdata-qemu.img", 40_000);
        folder.WriteText(@"Users\alice\.android\avd\pixel.ini", $"path={deviceFolder}\n");
        File.SetLastWriteTimeUtc(Path.Join(deviceFolder, "config.ini"), DeviceLastUsed.UtcDateTime.AddDays(-30));
        File.SetLastWriteTimeUtc(userData, DeviceLastUsed.UtcDateTime);
        folder.CreateFile(@"Users\alice\AppData\Local\Android\Sdk\system-images\android-34\google_apis\x86_64\system.img", 60_000);
        folder.CreateFile(@"Users\alice\AppData\Local\Android\Sdk\system-images\android-33\default\x86_64\system.img", 55_000);
    }

    private void CreateKits()
    {
        folder.CreateFile(@"Program Files\dotnet\sdk\9.0.100\dotnet.dll", 7_000);
        folder.CreateFile(@"Program Files\dotnet\sdk\10.0.100\dotnet.dll", 8_000);
        folder.CreateFile(@"Program Files\dotnet\sdk\10.0.200-preview.1.25001.1\dotnet.dll", 9_000);
        folder.CreateFolder(@"Program Files\dotnet\sdk\NuGetFallbackFolder");
        folder.CreateFile(@"Program Files\dotnet\packs\Microsoft.Android.Sdk.Windows\35.0.1\data.dll", 5_000);
        folder.CreateFile(@"Program Files\dotnet\packs\Microsoft.Android.Sdk.Windows\36.0.0\data.dll", 6_000);
        folder.CreateFile(@"Program Files (x86)\Windows Kits\10\Include\10.0.22621.0\um\windows.h", 4_000);
        folder.CreateFile(@"Program Files (x86)\Windows Kits\10\Include\10.0.26100.0\um\windows.h", 4_500);
        folder.CreateFile(@"Program Files (x86)\Windows Kits\10\Lib\10.0.22621.0\um\x64\kernel32.lib", 3_000);
    }

    private void CreateVirtualMachines()
    {
        folder.CreateFile(@"Hyper-V\Lab\Virtual Hard Disks\Lab.vhdx", 70_000);
        folder.CreateFile(@"Hyper-V\Lab\Virtual Hard Disks\Lab_6F1C2D3E.avhdx", 20_000);
        folder.CreateFile(@"Hyper-V\Lab\Virtual Machines\Lab.vmcx", 1_000);
        folder.CreateFile(@"VMware\Dev\Dev.vmdk", 65_000);
        folder.CreateFile(@"VMware\Dev\Dev-000001.vmdk", 15_000);
        folder.CreateFile(@"VMware\Dev\Dev-Snapshot1.vmsn", 2_000);
        folder.CreateFile(@"VMware\Dev\Dev.vmx", 500);
    }

    private void CreateGames()
    {
        string steamRoot = folder.PathOf("Steam").Replace(@"\", @"\\", StringComparison.Ordinal);
        folder.WriteText(@"Steam\steamapps\libraryfolders.vdf", $"\"libraryfolders\"\n{{\n\t\"0\"\n\t{{\n\t\t\"path\"\t\t\"{steamRoot}\"\n\t}}\n}}\n");
        folder.WriteText(@"Steam\steamapps\appmanifest_100.acf", "\"AppState\"\n{\n\t\"appid\"\t\t\"100\"\n\t\"name\"\t\t\"Big Game\"\n\t\"installdir\"\t\t\"BigGame\"\n}\n");
        folder.CreateFile(@"Steam\steamapps\common\BigGame\data.pak", 30_000);

        string epicGame = folder.PathOf(@"Games\EpicGame").Replace(@"\", @"\\", StringComparison.Ordinal);
        folder.WriteText(@"ProgramData\Epic\EpicGamesLauncher\Data\Manifests\epic.item", $"{{ \"DisplayName\": \"Epic Game\", \"InstallLocation\": \"{epicGame}\" }}");
        folder.CreateFile(@"Games\EpicGame\content.pak", 25_000);

        folder.CreateFile(@"XboxGames\Racing\Content\game.exe", 20_000);
        folder.CreateFile(@"XboxGames\Tiny\Content\game.exe", 100);
    }
    #endregion

    #region Static Methods
    /// <summary>
    /// The real git repository service over the given runner, with the git found on PATH.
    /// </summary>
    public static GitCommandRepository CreateGitRepository(IProcessRunner runner)
    {
        return new GitCommandRepository(runner, GitExecutableLocator.Find(Environment.GetEnvironmentVariable("PATH")));
    }

    public static List<IInstalledGameSource> CreateGameSources()
    {
        return [new SteamGameSource(), new EpicGameSource(), new XboxGameSource()];
    }
    #endregion

    #region Interface Implementations
    void IDisposable.Dispose()
    {
        ((IDisposable)folder).Dispose();
    }
    #endregion
}
