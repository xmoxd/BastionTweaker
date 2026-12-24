using Bastion.Core.Enums;
using Bastion.Core.Interfaces;
using Bastion.Core.Models;

namespace Bastion.App.SampleData;

/// <summary>
/// Locked files on the fictional PC: the sample report is held by an app and a service until
/// they are closed. Paths are taken as they are and deleting only forgets them.
/// </summary>
public sealed class SampleUnlockMachine : IHolderFinder, IUnlockFileSystem
{
    #region Constants
    public const string HeldFile = @"C:\Users\alex\Documents\Contoso\Quarterly report.xlsx";
    #endregion

    #region Fields
    private readonly Lock gate = new Lock();
    private readonly HashSet<string> deleted = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
    private readonly List<SampleHeldProcess> holders;
    #endregion

    public SampleUnlockMachine(TimeProvider timeProvider)
    {
        DateTimeOffset startedAt = timeProvider.GetUtcNow().AddHours(-3);
        holders =
        [
            new SampleHeldProcess { ProcessId = 14_872, Name = "Contoso Sheets", ImagePath = @"C:\Program Files\Contoso\Office\csheets.exe", StartTime = startedAt, Kind = HolderKind.App },
            new SampleHeldProcess { ProcessId = 6_204, Name = "Fabrikam Cloud Drive", ImagePath = @"C:\Users\alex\AppData\Local\Fabrikam\Drive\fdrive.exe", StartTime = startedAt, Kind = HolderKind.BackgroundProcess },
            new SampleHeldProcess { ProcessId = 3_388, Name = "Fabrikam Cloud Drive Sync", ImagePath = @"C:\Program Files\Fabrikam\Drive\fsync.exe", StartTime = startedAt, Kind = HolderKind.Service, ServiceName = "FabrikamSync" }
        ];
    }

    #region Public Methods
    public Task<HolderSearch> FindAsync(string finalPath, bool isFolder, CancellationToken cancellationToken)
    {
        if (!string.Equals(finalPath, HeldFile, StringComparison.OrdinalIgnoreCase))
            return Task.FromResult(new HolderSearch([], HolderSearchStatus.Complete));

        IReadOnlyList<IHeldProcess> running = holders.Where(holder => !holder.HasExited).ToList();
        return Task.FromResult(new HolderSearch(running, HolderSearchStatus.Complete));
    }

    public string? ResolveFinalPath(string path)
    {
        lock (gate)
        {
            return deleted.Contains(path) ? null : Path.GetFullPath(path);
        }
    }

    public bool IsFolder(string path)
    {
        return !Path.HasExtension(path);
    }

    public string? Delete(string path)
    {
        lock (gate)
        {
            deleted.Add(path);
        }

        return null;
    }

    public Task<RecycleResult> MoveToRecycleBinAsync(string path, CancellationToken cancellationToken)
    {
        lock (gate)
        {
            deleted.Add(path);
        }

        return Task.FromResult(RecycleResult.Moved);
    }
    #endregion
}
