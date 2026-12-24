using Bastion.Core.Models;

namespace Bastion.Core.Interfaces;

/// <summary>
/// Finds the biggest files and folders on chosen drives with the signed-in person's own
/// rights, never inside system, protected or installed programs' folders.
/// </summary>
public interface ILargeFileScanner
{
    public Task<LargeFileReport> ScanAsync(LargeFileRequest request, IProgress<DiskMapProgress>? progress, CancellationToken cancellationToken);
}
