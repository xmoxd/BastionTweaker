using System.Net;
using System.Net.Http.Headers;
using System.Runtime.InteropServices;
using Bastion.Core.Enums;
using Bastion.Core.Exceptions;
using Bastion.Core.Interfaces;
using Bastion.Core.Models;

namespace Bastion.Windows.Updates;

/// <summary>
/// Asks GitHub's releases API for the latest release of xmoxd/BastionTweaker. Drafts and
/// pre-releases are never offered; GitHub leaves them out of "latest" already.
/// </summary>
public sealed class GitHubReleaseSource : IReleaseSource
{
    #region Constants
    public const string LatestReleaseUrl = "https://api.github.com/repos/xmoxd/BastionTweaker/releases/latest";
    private const string ApiVersion = "2022-11-28";
    #endregion

    #region Static Fields
    private static readonly TimeSpan requestTime = TimeSpan.FromSeconds(30);
    #endregion

    #region Public Methods
    public async Task<ReleaseInfo?> GetLatestAsync(CancellationToken cancellationToken)
    {
        using CancellationTokenSource limit = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        limit.CancelAfter(requestTime);
        using HttpRequestMessage request = new HttpRequestMessage(HttpMethod.Get, LatestReleaseUrl);
        request.Headers.Accept.Add(new MediaTypeWithQualityHeaderValue("application/vnd.github+json"));
        request.Headers.Add("X-GitHub-Api-Version", ApiVersion);

        try
        {
            using HttpResponseMessage response = await GitHubHttp.Client.SendAsync(request, limit.Token).ConfigureAwait(false);

            // A repository without a published release yet.
            if (response.StatusCode == HttpStatusCode.NotFound)
                return null;

            if (!response.IsSuccessStatusCode)
                throw new UpdateException(UpdateProblem.Refused, string.Concat(((int)response.StatusCode).ToString(System.Globalization.CultureInfo.InvariantCulture), " ", response.ReasonPhrase));

            string json = await response.Content.ReadAsStringAsync(limit.Token).ConfigureAwait(false);
            return GitHubReleaseParser.Parse(json, Architecture());
        }
        catch (HttpRequestException exception)
        {
            throw new UpdateException(UpdateProblem.Offline, exception.Message, exception);
        }
        catch (OperationCanceledException exception) when (!cancellationToken.IsCancellationRequested)
        {
            throw new UpdateException(UpdateProblem.Offline, exception.Message, exception);
        }
    }
    #endregion

    #region Static Methods
    /// <summary>
    /// The processor name the setup programs carry: x64 or arm64.
    /// </summary>
    public static string Architecture()
    {
        return RuntimeInformation.ProcessArchitecture == System.Runtime.InteropServices.Architecture.Arm64 ? "arm64" : "x64";
    }
    #endregion
}
