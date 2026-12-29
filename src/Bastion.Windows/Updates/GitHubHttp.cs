using System.Net.Http.Headers;
using System.Reflection;

namespace Bastion.Windows.Updates;

/// <summary>
/// The one connection Bastion keeps for GitHub. It names itself only as Bastion Tweaker
/// and its version, as GitHub asks every program to.
/// </summary>
internal static class GitHubHttp
{
    #region Static Fields
    private static readonly HttpClient client = Create();
    #endregion

    #region Properties
    public static HttpClient Client
    {
        get
        {
            return client;
        }
    }
    #endregion

    #region Static Methods
    private static HttpClient Create()
    {
        HttpClient created = new HttpClient(new SocketsHttpHandler { AutomaticDecompression = System.Net.DecompressionMethods.All, PooledConnectionLifetime = TimeSpan.FromMinutes(10) })
        {
            // Each request has its own time limit through its cancellation.
            Timeout = Timeout.InfiniteTimeSpan
        };
        Version? version = typeof(GitHubHttp).Assembly.GetName().Version;
        created.DefaultRequestHeaders.UserAgent.Add(new ProductInfoHeaderValue("BastionTweaker", version == null ? "0" : version.ToString(3)));
        return created;
    }
    #endregion
}
