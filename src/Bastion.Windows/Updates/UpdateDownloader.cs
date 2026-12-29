using System.Security.Cryptography;
using Bastion.Core.Enums;
using Bastion.Core.Exceptions;
using Bastion.Core.Interfaces;
using Bastion.Core.Models;

namespace Bastion.Windows.Updates;

/// <summary>
/// Downloads the setup program into %ProgramData%\Bastion Tweaker\updates, which only
/// administrators can change, so nothing else can swap the file between the check and the
/// install.
///
/// Flow: refuse a release without a SHA-256 fingerprint → remove earlier downloads →
/// stream the file to a ".download" name while hashing it → compare the size and the
/// fingerprint → delete it on a mismatch, otherwise give it its own name.
/// </summary>
public sealed class UpdateDownloader : IUpdateDownloader
{
    #region Constants
    public const string FolderName = "updates";
    private const string PartialSuffix = ".download";
    private const int BufferSize = 81920;
    private const long ReportEvery = 512 * 1024;
    #endregion

    #region Fields
    private readonly IAppDataFolder dataFolder;
    private readonly Func<HttpClient> client;
    #endregion

    public UpdateDownloader(IAppDataFolder dataFolder) : this(dataFolder, () => GitHubHttp.Client)
    {
    }

    public UpdateDownloader(IAppDataFolder dataFolder, Func<HttpClient> client)
    {
        this.dataFolder = dataFolder;
        this.client = client;
    }

    #region Public Methods
    public async Task<string> DownloadAsync(ReleaseInfo release, IProgress<long> progress, CancellationToken cancellationToken)
    {
        if (release.Sha256.Length == 0)
            throw new UpdateException(UpdateProblem.NoFingerprint, "GitHub published no SHA-256 fingerprint for " + release.AssetName + ".");

        if (!release.DownloadUrl.StartsWith(GitHubReleaseParser.DownloadPrefix, StringComparison.Ordinal) || release.AssetName.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0)
            throw new UpdateException(UpdateProblem.BadRelease, "The setup program's link is not on Bastion's repository.");

        string folder;
        string partial;
        string target;

        try
        {
            folder = dataFolder.GetFolder(FolderName);
            RemoveEarlierDownloads(folder);
            target = Path.Join(folder, release.AssetName);
            partial = target + PartialSuffix;
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            throw new UpdateException(UpdateProblem.Disk, exception.Message, exception);
        }

        string actual;
        long received;

        try
        {
            (actual, received) = await SaveAsync(release.DownloadUrl, partial, progress, cancellationToken).ConfigureAwait(false);
        }
        catch (HttpRequestException exception)
        {
            Delete(partial);
            throw new UpdateException(UpdateProblem.Offline, exception.Message, exception);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            Delete(partial);
            throw new UpdateException(UpdateProblem.Disk, exception.Message, exception);
        }
        catch (OperationCanceledException)
        {
            Delete(partial);
            throw;
        }

        if (!string.Equals(actual, release.Sha256, StringComparison.OrdinalIgnoreCase) || (release.Size > 0 && received != release.Size))
        {
            Delete(partial);
            throw new UpdateMismatchException(release.Sha256, actual, "The downloaded file's SHA-256 fingerprint is " + actual + ", GitHub published " + release.Sha256 + ".");
        }

        try
        {
            File.Move(partial, target, true);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            Delete(partial);
            throw new UpdateException(UpdateProblem.Disk, exception.Message, exception);
        }

        return target;
    }
    #endregion

    #region Private Methods
    private async Task<(string Sha256, long Received)> SaveAsync(string url, string path, IProgress<long> progress, CancellationToken cancellationToken)
    {
        using HttpResponseMessage response = await client().GetAsync(url, HttpCompletionOption.ResponseHeadersRead, cancellationToken).ConfigureAwait(false);

        if (!response.IsSuccessStatusCode)
            throw new HttpRequestException(string.Concat(((int)response.StatusCode).ToString(System.Globalization.CultureInfo.InvariantCulture), " ", response.ReasonPhrase), null, response.StatusCode);

        using IncrementalHash hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        byte[] buffer = new byte[BufferSize];
        long received = 0;
        long reported = 0;

        using (Stream source = await response.Content.ReadAsStreamAsync(cancellationToken).ConfigureAwait(false))
        using (FileStream file = new FileStream(path, FileMode.Create, FileAccess.Write, FileShare.None, BufferSize, true))
        {
            int read;

            while ((read = await source.ReadAsync(buffer, cancellationToken).ConfigureAwait(false)) > 0)
            {
                hash.AppendData(buffer, 0, read);
                await file.WriteAsync(buffer.AsMemory(0, read), cancellationToken).ConfigureAwait(false);
                received += read;

                if (received - reported >= ReportEvery)
                {
                    reported = received;
                    progress.Report(received);
                }
            }
        }

        progress.Report(received);
        return (Convert.ToHexStringLower(hash.GetHashAndReset()), received);
    }
    #endregion

    #region Static Methods
    private static void RemoveEarlierDownloads(string folder)
    {
        foreach (string file in Directory.EnumerateFiles(folder))
            File.Delete(file);
    }

    private static void Delete(string path)
    {
        try
        {
            File.Delete(path);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
        }
    }
    #endregion
}
