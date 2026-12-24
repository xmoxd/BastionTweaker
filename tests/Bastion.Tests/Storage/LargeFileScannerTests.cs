using Bastion.Core.Interfaces;
using Bastion.Core.Models;
using Bastion.Core.Services;
using Bastion.Tests.Doubles;
using Bastion.Tests.Fixtures;
using Bastion.Windows.Storage;
using Bastion.Windows.Storage.LargeFiles;
using Bastion.Windows.UserFiles;

namespace Bastion.Tests.Storage;

/// <summary>
/// What Large files lists from a drive, here a test folder standing for one: big files,
/// folders that are more than their big files, games as a whole, and nothing inside a
/// system, protected or installed program's folder.
/// </summary>
public sealed class LargeFileScannerTests : IDisposable
{
    #region Constants
    private const long Minimum = 100_000;
    #endregion

    #region Fields
    private readonly TemporaryFolder folder = new TemporaryFolder();
    #endregion

    public LargeFileScannerTests()
    {
        folder.CreateFile(@"Users\alex\Videos\Holiday 2025.mp4", 400_000);
        folder.CreateFile(@"Users\alex\Downloads\Win11_English_x64.iso", 300_000);
        folder.CreateFile(@"Users\alex\Downloads\notes.txt", 1_000);

        for (int index = 0; index < 12; index++)
            folder.CreateFile($@"Users\alex\Videos\Recordings\clip{index}.mp4", 30_000);

        folder.CreateFile(@"Windows\System32\huge.bin", 900_000);
        folder.CreateFile(@"Program Files\Tool\big.dat", 800_000);
        folder.CreateFile(@"Users\alex\AppData\Local\Programs\Editor\editor.dat", 700_000);
        folder.CreateFile(@"Games\SteamLibrary\steamapps\common\Racing\racing.pak", 600_000);
    }

    #region Public Methods
    [Fact]
    public async Task BigFilesFoldersAndGamesAreListedAndForbiddenFoldersNeverAreAsync()
    {
        LargeFileReport report = await ScanAsync();

        Dictionary<string, LargeFileItem> byPath = report.Items.ToDictionary(item => Path.GetRelativePath(folder.Root, item.Path), StringComparer.OrdinalIgnoreCase);
        Assert.Equal(
            [@"Games\SteamLibrary\steamapps\common\Racing", @"Users\alex\Downloads\Win11_English_x64.iso", @"Users\alex\Videos\Holiday 2025.mp4", @"Users\alex\Videos\Recordings"],
            byPath.Keys.Order(StringComparer.OrdinalIgnoreCase));
        Assert.Equal(("Adventure Works Racing", "Steam", true), (byPath[@"Games\SteamLibrary\steamapps\common\Racing"].GameName, byPath[@"Games\SteamLibrary\steamapps\common\Racing"].GameSource, byPath[@"Games\SteamLibrary\steamapps\common\Racing"].IsFolder));
        Assert.Equal((true, 12L), (byPath[@"Users\alex\Videos\Recordings"].IsFolder, byPath[@"Users\alex\Videos\Recordings"].FileCount));
        Assert.False(byPath[@"Users\alex\Videos\Holiday 2025.mp4"].IsFolder);
        Assert.Equal(report.Items.OrderByDescending(item => item.SizeOnDisk).Select(item => item.Path), report.Items.Select(item => item.Path));
    }

    [Fact]
    public void BoundariesComeFromTheMachinesFoldersUninstallEntriesAndGames()
    {
        StorageLocations locations = new StorageLocations
        {
            SystemDrive = @"C:\",
            WindowsDirectory = @"C:\Windows",
            ProgramFiles = @"C:\Program Files",
            ProgramFilesX86 = @"C:\Program Files (x86)",
            ProgramData = @"C:\ProgramData",
            UserProfiles = [new UserProfileLocation { UserName = "alex", ProfilePath = @"C:\Users\alex", LocalAppDataPath = @"C:\Users\alex\AppData\Local" }]
        };
        UninstallEntry[] entries =
        [
            new UninstallEntry { KeyName = "Editor", InstallLocation = @"C:\Users\alex\AppData\Local\Programs\Editor\" },
            new UninstallEntry { KeyName = "Odd", InstallLocation = @"D:\" },
            new UninstallEntry { KeyName = "Profile", InstallLocation = @"C:\Users\alex" },
            new UninstallEntry { KeyName = "Steam App 1", InstallLocation = @"D:\SteamLibrary\steamapps\common\Racing" }
        ];
        InstalledGame[] games = [new InstalledGame { Name = "Racing", InstallPath = @"D:\SteamLibrary\steamapps\common\Racing", Source = "Steam" }];

        LargeFileBoundaries boundaries = LargeFileBoundaries.Create(locations, [@"C:\", @"D:\"], entries, games);

        Assert.True(boundaries.IsForbidden(@"C:\Windows\System32\big.dll"));
        Assert.True(boundaries.IsForbidden(@"D:\System Volume Information"));
        Assert.True(boundaries.IsForbidden(@"C:\pagefile.sys"));
        Assert.True(boundaries.IsForbidden(@"C:\Users\alex\AppData\Local\Programs\Editor\editor.dat"));
        Assert.True(boundaries.IsForbidden(@"C:\Users\alex\AppData\Local"));
        Assert.False(boundaries.IsInsideForbidden(@"C:\Users\alex\AppData\Local"));
        Assert.False(boundaries.IsForbidden(@"C:\Users\alex\Videos"));
        Assert.False(boundaries.IsForbidden(@"D:\Movies"));
        Assert.False(boundaries.IsForbidden(@"D:\SteamLibrary\steamapps\common\Racing"));
        Assert.Equal("Racing", boundaries.FindGame(@"D:\SteamLibrary\steamapps\common\Racing\data.pak")?.Name);
        Assert.Equal("Racing", boundaries.FindGame(@"D:\SteamLibrary")?.Name);
    }
    #endregion

    #region Private Methods
    private async Task<LargeFileReport> ScanAsync()
    {
        FixedBoundaries boundaries = new FixedBoundaries(new LargeFileBoundaries(
            [folder.PathOf("Windows"), folder.PathOf(@"Program Files"), folder.PathOf(@"Users\alex\AppData\Local\Programs\Editor")],
            [new InstalledGame { Name = "Adventure Works Racing", InstallPath = folder.PathOf(@"Games\SteamLibrary\steamapps\common\Racing"), Source = "Steam" }]));
        LargeFileScanner scanner = new LargeFileScanner(new DiskMap(), new CurrentUserRights(), boundaries, new FixedTimeProvider(DateTimeOffset.UtcNow));
        return await scanner.ScanAsync(new LargeFileRequest { DriveRoots = [folder.Root], MinimumSize = Minimum }, null, TestContext.Current.CancellationToken);
    }
    #endregion

    #region Interface Implementations
    void IDisposable.Dispose()
    {
        ((IDisposable)folder).Dispose();
    }
    #endregion

    private sealed class FixedBoundaries : ILargeFileBoundariesSource
    {
        private readonly LargeFileBoundaries boundaries;

        public FixedBoundaries(LargeFileBoundaries boundaries)
        {
            this.boundaries = boundaries;
        }

        public LargeFileBoundaries GetBoundaries()
        {
            return boundaries;
        }
    }
}
