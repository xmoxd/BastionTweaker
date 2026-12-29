using System.Net;
using System.Security.Cryptography;
using Bastion.Core.Enums;
using Bastion.Core.Exceptions;
using Bastion.Core.Models;
using Bastion.Tests.Doubles;
using Bastion.Tests.Fixtures;
using Bastion.Windows.Updates;

namespace Bastion.Tests.Updates;

/// <summary>
/// The download against a fake GitHub: a file that matches its fingerprint is kept under
/// its own name, one that does not is deleted, and a release without a fingerprint is not
/// downloaded at all.
/// </summary>
public sealed class UpdateDownloaderTests : IDisposable
{
    #region Constants
    private const string AssetName = "BastionTweaker-0.7.0-setup-x64.exe";
    #endregion

    #region Fields
    private readonly TemporaryFolder folder = new TemporaryFolder();
    private readonly FixedAppDataFolder appData;
    private readonly byte[] setup = new byte[700_000];
    #endregion

    public UpdateDownloaderTests()
    {
        appData = new FixedAppDataFolder(folder.CreateFolder("BastionData"));
        RandomNumberGenerator.Fill(setup);
    }

    #region Public Methods
    [Fact]
    public async Task AMatchingFileIsKeptAndEarlierDownloadsAreRemoved()
    {
        string updates = appData.GetFolder(UpdateDownloader.FolderName);
        File.WriteAllText(Path.Join(updates, "BastionTweaker-0.6.9-setup-x64.exe"), "old");
        List<long> reported = [];
        using HttpClient client = new HttpClient(new FixedAnswer(setup));
        UpdateDownloader downloader = new UpdateDownloader(appData, () => client);

        string path = await downloader.DownloadAsync(Release(Fingerprint(setup)), new SynchronousProgress(reported), CancellationToken.None);

        Assert.Equal(Path.Join(updates, AssetName), path);
        Assert.Equal(setup, File.ReadAllBytes(path));
        Assert.Equal([AssetName], Directory.GetFiles(updates).Select(Path.GetFileName));
        Assert.Equal(setup.Length, reported[^1]);
    }

    [Fact]
    public async Task AFileThatDoesNotMatchIsDeleted()
    {
        using HttpClient client = new HttpClient(new FixedAnswer(setup));
        UpdateDownloader downloader = new UpdateDownloader(appData, () => client);
        string expected = new string('a', 64);

        UpdateMismatchException problem = await Assert.ThrowsAsync<UpdateMismatchException>(() => downloader.DownloadAsync(Release(expected), new SynchronousProgress([]), CancellationToken.None));

        Assert.Equal(expected, problem.Expected);
        Assert.Equal(Fingerprint(setup), problem.Actual);
        Assert.Empty(Directory.GetFiles(appData.GetFolder(UpdateDownloader.FolderName)));
    }

    [Fact]
    public async Task AReleaseWithoutAFingerprintIsNotDownloaded()
    {
        FixedAnswer answer = new FixedAnswer(setup);
        using HttpClient client = new HttpClient(answer);
        UpdateDownloader downloader = new UpdateDownloader(appData, () => client);

        UpdateException problem = await Assert.ThrowsAsync<UpdateException>(() => downloader.DownloadAsync(Release(string.Empty), new SynchronousProgress([]), CancellationToken.None));

        Assert.Equal(UpdateProblem.NoFingerprint, problem.Problem);
        Assert.Equal(0, answer.Requests);
    }

    [Fact]
    public async Task AFailedDownloadLeavesNothingBehind()
    {
        using HttpClient client = new HttpClient(new FixedAnswer(setup, HttpStatusCode.NotFound));
        UpdateDownloader downloader = new UpdateDownloader(appData, () => client);

        UpdateException problem = await Assert.ThrowsAsync<UpdateException>(() => downloader.DownloadAsync(Release(Fingerprint(setup)), new SynchronousProgress([]), CancellationToken.None));

        Assert.Equal(UpdateProblem.Offline, problem.Problem);
        Assert.Empty(Directory.GetFiles(appData.GetFolder(UpdateDownloader.FolderName)));
    }
    #endregion

    #region Private Methods
    private ReleaseInfo Release(string fingerprint)
    {
        return new ReleaseInfo { Version = new Version(0, 7, 0), AssetName = AssetName, DownloadUrl = GitHubReleaseParser.DownloadPrefix + "v0.7.0/" + AssetName, Size = setup.Length, Sha256 = fingerprint };
    }
    #endregion

    #region Interface Implementations
    void IDisposable.Dispose()
    {
        ((IDisposable)folder).Dispose();
    }
    #endregion

    #region Static Methods
    private static string Fingerprint(byte[] bytes)
    {
        return Convert.ToHexStringLower(SHA256.HashData(bytes));
    }
    #endregion

    private sealed class FixedAnswer : HttpMessageHandler
    {
        private readonly byte[] content;
        private readonly HttpStatusCode status;

        public FixedAnswer(byte[] content, HttpStatusCode status = HttpStatusCode.OK)
        {
            this.content = content;
            this.status = status;
        }

        public int Requests { get; private set; }

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            Requests++;
            return Task.FromResult(new HttpResponseMessage(status) { Content = new ByteArrayContent(content) });
        }
    }

    private sealed class SynchronousProgress : IProgress<long>
    {
        private readonly List<long> reported;

        public SynchronousProgress(List<long> reported)
        {
            this.reported = reported;
        }

        public void Report(long value)
        {
            reported.Add(value);
        }
    }
}
