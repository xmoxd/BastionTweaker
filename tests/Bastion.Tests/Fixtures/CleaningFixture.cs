using Bastion.Agent.Enums;
using Bastion.Agent.Hosting;
using Bastion.Agent.Interfaces;
using Bastion.Core.Interfaces;
using Bastion.Core.Models;
using Bastion.Tests.Doubles;
using Bastion.Windows.Processes;
using Bastion.Windows.Storage.Sources;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Hosting;

namespace Bastion.Tests.Fixtures;

/// <summary>
/// The machine fixture prepared for cleaning. Alice is the account running Bastion; Bob is
/// another account. Temporary files in Alice's, Bob's and Windows' temporary folders are
/// cleaned only when three days old; each folder also holds a fresh file, written now,
/// that must stay. The clock stands still at the
/// moment the fixture was made, and Bastion's data goes to a folder inside the fixture.
/// </summary>
public sealed class CleaningFixture : IDisposable
{
    #region Constants
    public const string TempFolder = @"Users\alice\AppData\Local\Temp";
    public const string BobTempFolder = @"Users\bob\AppData\Local\Temp";
    public const string HttpCacheFolder = @"Users\alice\AppData\Local\NuGet\v3-cache";
    public const string SourceFolder = @"Users\alice\source";
    public const string WindowsTempFolder = @"Windows\Temp";
    #endregion

    #region Static Fields
    public static readonly TimeSpan OldAge = TimeSpan.FromDays(3);

    /// <summary>
    /// Every file a clean of this machine deletes, relative to the fixture's root, and
    /// nothing else.
    /// </summary>
    public static readonly string[] PlannedFiles =
    [
        $@"{SourceFolder}\App\bin\Debug\App.dll",
        $@"{SourceFolder}\App\obj\project.assets.json",
        $@"{SourceFolder}\Lib\obj\project.assets.json",
        $@"{HttpCacheFolder}\feed\index.json",
        $@"{TempFolder}\download.tmp",
        $@"{TempFolder}\work\old.log",
        $@"{TempFolder}\work\nested\old.bin",
        $@"{BobTempFolder}\old.tmp",
        $@"{WindowsTempFolder}\setup.log"
    ];
    #endregion

    #region Fields
    private readonly MachineFixture machine = new MachineFixture();
    #endregion

    #region Properties
    public MachineFixture Machine
    {
        get
        {
            return machine;
        }
    }

    public TemporaryFolder Folder
    {
        get
        {
            return machine.Folder;
        }
    }

    public StorageLocations Locations { get; }

    public FixedTimeProvider Time { get; }

    public FixedAppDataFolder AppData { get; }

    public string AppDataRoot { get; }

    /// <summary>
    /// Where the .NET tooling says the NuGet folders are. Tests may point it elsewhere.
    /// </summary>
    public FixedNuGetLocator NuGetLocator { get; set; }

    /// <summary>
    /// How the agent asks git about folders. By default the real git on PATH, run
    /// unelevated; tests may replace it.
    /// </summary>
    public IGitRepository GitRepository { get; set; }

    /// <summary>
    /// Paths excluded without asking. None by default, so the repository the tests run
    /// from plays no part; tests may point it at a repository in the fixture.
    /// </summary>
    public IAutomaticExclusionSource AutomaticExclusions { get; set; } = new FixedAutomaticExclusions([]);

    /// <summary>
    /// Answers DISM's component store analysis with the recorded sample and remembers each run.
    /// </summary>
    public RecordedProcessRunner DismRunner { get; } = new RecordedProcessRunner(0, DismSamples.AnalyzeComponentStore);
    #endregion

    public CleaningFixture()
    {
        Time = new FixedTimeProvider(DateTimeOffset.UtcNow);
        AppDataRoot = Folder.CreateFolder("BastionData");
        AppData = new FixedAppDataFolder(AppDataRoot);
        NuGetLocator = machine.CreateNuGetLocator();
        GitRepository = CreateGitRepository(new ProcessRunner());

        string bobProfile = Folder.CreateFolder(@"Users\bob");
        Folder.CreateFile($@"{BobTempFolder}\old.tmp", 5_000);
        Folder.CreateFile($@"{TempFolder}\work\old.log", 7_000);
        Folder.CreateFile($@"{TempFolder}\work\nested\old.bin", 9_000);
        Folder.CreateFile($@"{TempFolder}\fresh.tmp", 2_000);
        Folder.CreateFile($@"{BobTempFolder}\fresh.tmp", 2_000);
        Folder.CreateFile($@"{WindowsTempFolder}\fresh.log", 2_000);

        foreach (string relativePath in new[] { $@"{TempFolder}\download.tmp", $@"{TempFolder}\work\old.log", $@"{TempFolder}\work\nested\old.bin", $@"{BobTempFolder}\old.tmp", $@"{WindowsTempFolder}\setup.log", $@"{HttpCacheFolder}\feed\index.json" })
        {
            MakeOld(relativePath);
        }

        MakeFolderOld($@"{TempFolder}\work\nested");
        MakeFolderOld($@"{TempFolder}\work");

        Locations = machine.Locations with
        {
            CurrentUserProfilePath = machine.ProfilePath,
            UserProfiles = [.. machine.Locations.UserProfiles, new UserProfileLocation { UserName = "bob", ProfilePath = bobProfile, LocalAppDataPath = Path.Join(bobProfile, @"AppData\Local") }]
        };
    }

    #region Public Methods
    /// <summary>
    /// Gives the file a write and creation time three days before the fixture's clock.
    /// </summary>
    public void MakeOld(string relativePath)
    {
        DateTime old = Time.GetUtcNow().Subtract(OldAge).UtcDateTime;
        File.SetCreationTimeUtc(Folder.PathOf(relativePath), old);
        File.SetLastWriteTimeUtc(Folder.PathOf(relativePath), old);
    }

    public void MakeFolderOld(string relativePath)
    {
        DateTime old = Time.GetUtcNow().Subtract(OldAge).UtcDateTime;
        Directory.SetCreationTimeUtc(Folder.PathOf(relativePath), old);
        Directory.SetLastWriteTimeUtc(Folder.PathOf(relativePath), old);
    }

    /// <summary>
    /// Runs the agent through its real host with this fixture's machine, clock and data folder.
    /// </summary>
    public async Task<AgentExitCode> RunAgentAsync(string[] arguments, IAgentConsole console)
    {
        using IHost host = BuildHost(arguments, console);
        AgentApplication application = host.Services.GetRequiredService<AgentApplication>();
        return await application.RunAsync(arguments, TestContext.Current.CancellationToken);
    }

    /// <summary>
    /// Builds the agent's services over this machine, the same ones the app uses for its
    /// in-process scan and clean.
    /// </summary>
    public IHost BuildHost(string[] arguments, IAgentConsole console)
    {
        HostApplicationBuilder builder = AgentHostBuilder.Create(arguments);
        builder.Services.Replace(ServiceDescriptor.Singleton(console));
        builder.Services.Replace(ServiceDescriptor.Singleton<IElevationService>(new FixedElevationService(true)));
        builder.Services.Replace(ServiceDescriptor.Singleton<IElevatedRelauncher>(new RecordingRelauncher(null)));
        builder.Services.Replace(ServiceDescriptor.Singleton<TimeProvider>(Time));
        builder.Services.Replace(ServiceDescriptor.Singleton<IAppDataFolder>(AppData));
        machine.ReplaceAgentServices(builder.Services, Locations);
        builder.Services.Replace(ServiceDescriptor.Singleton<IComponentStoreAnalyzer>(new DismComponentStoreAnalyzer(DismRunner)));
        builder.Services.Replace(ServiceDescriptor.Singleton<INuGetLocator>(NuGetLocator));
        builder.Services.Replace(ServiceDescriptor.Singleton(GitRepository));
        builder.Services.Replace(ServiceDescriptor.Singleton(AutomaticExclusions));
        return builder.Build();
    }

    public HashSet<string> ListFiles()
    {
        EnumerationOptions options = new EnumerationOptions { RecurseSubdirectories = true, AttributesToSkip = FileAttributes.ReparsePoint, IgnoreInaccessible = true };
        return Directory.EnumerateFiles(Folder.Root, "*", options).Where(path => !path.StartsWith(AppDataRoot, StringComparison.OrdinalIgnoreCase)).ToHashSet(StringComparer.OrdinalIgnoreCase);
    }
    #endregion

    #region Interface Implementations
    void IDisposable.Dispose()
    {
        ((IDisposable)machine).Dispose();
    }
    #endregion

    #region Static Methods
    /// <summary>
    /// The real git repository service over the given runner, with the git found on PATH.
    /// </summary>
    public static GitCommandRepository CreateGitRepository(IProcessRunner runner)
    {
        return MachineFixture.CreateGitRepository(runner);
    }
    #endregion
}
