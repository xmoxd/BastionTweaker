using Bastion.Core.Models;

namespace Bastion.Core.Interfaces;

/// <summary>
/// Downloads a release's setup program into Bastion's own data folder and checks it.
/// </summary>
public interface IUpdateDownloader
{
    /// <summary>
    /// Downloads the setup program, reporting the bytes received so far, and returns its
    /// path once its SHA-256 fingerprint matches the one GitHub published. A file that does
    /// not match is deleted and <see cref="Exceptions.UpdateMismatchException"/> thrown;
    /// other failures throw <see cref="Exceptions.UpdateException"/>.
    /// </summary>
    public Task<string> DownloadAsync(ReleaseInfo release, IProgress<long> progress, CancellationToken cancellationToken);
}
