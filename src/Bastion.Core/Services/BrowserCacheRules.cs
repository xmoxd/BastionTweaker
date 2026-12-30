using Bastion.Core.Models;

namespace Bastion.Core.Services;

/// <summary>
/// Which browser folders a clean may empty, shared by planning and deleting. Only cache
/// folders are named: for Edge, Chrome and Brave each profile's Cache, Code Cache and
/// GPUCache; for Firefox each profile's cache2 under the local application data folder.
/// Cookies, history, passwords, sessions and site storage live elsewhere in the profile
/// and are never named here, so they are never planned or deleted.
/// </summary>
public static class BrowserCacheRules
{
    #region Constants
    private const string ChromiumDefaultProfile = "Default";
    private const string ChromiumProfilePattern = "Profile *";
    private const string FirefoxProfilePattern = "*";
    #endregion

    #region Static Fields
    private static readonly string[] chromiumCacheNames = ["Cache", "Code Cache", "GPUCache"];
    private static readonly string[] firefoxCacheNames = ["cache2"];
    private static readonly BrowserDefinition[] browsers =
    [
        new BrowserDefinition("Microsoft Edge", "msedge", @"Microsoft\Edge\User Data", false),
        new BrowserDefinition("Google Chrome", "chrome", @"Google\Chrome\User Data", false),
        new BrowserDefinition("Brave", "brave", @"BraveSoftware\Brave-Browser\User Data", false),
        new BrowserDefinition("Firefox", "firefox", @"Mozilla\Firefox\Profiles", true)
    ];
    #endregion

    #region Static Methods
    /// <summary>
    /// Every browser profile folder under the account's local application data folder,
    /// leaving out links and other reparse points.
    /// </summary>
    public static IReadOnlyList<BrowserProfile> GetProfiles(string localAppData)
    {
        List<BrowserProfile> profiles = [];

        foreach (BrowserDefinition browser in browsers)
        {
            string root = Path.Join(localAppData, browser.ProfilesPath);
            IEnumerable<string> folders = browser.IsFirefox ? ListPlainFolders(root, FirefoxProfilePattern) : ListPlainFolders(root, ChromiumDefaultProfile).Concat(ListPlainFolders(root, ChromiumProfilePattern));

            foreach (string folder in folders)
            {
                profiles.Add(new BrowserProfile
                {
                    BrowserName = browser.Name,
                    ProcessName = browser.ProcessName,
                    Path = StoragePath.Normalize(folder),
                    CacheFolderNames = browser.IsFirefox ? firefoxCacheNames : chromiumCacheNames
                });
            }
        }

        return profiles;
    }

    /// <summary>
    /// The profile a cache folder belongs to when the folder is one of the cache folders
    /// directly inside a browser profile of the account, or null otherwise.
    /// </summary>
    public static BrowserProfile? FindProfile(string cacheFolder, string localAppData)
    {
        string path = StoragePath.Normalize(cacheFolder);
        string? parent = Path.GetDirectoryName(path);
        string name = Path.GetFileName(path);

        if (parent == null)
            return null;

        return GetProfiles(localAppData).FirstOrDefault(profile => string.Equals(profile.Path, parent, StringComparison.OrdinalIgnoreCase) && profile.CacheFolderNames.Contains(name, StringComparer.OrdinalIgnoreCase));
    }

    private static List<string> ListPlainFolders(string parent, string pattern)
    {
        try
        {
            return new DirectoryInfo(parent)
                .EnumerateDirectories(pattern)
                .Where(folder => (folder.Attributes & FileAttributes.ReparsePoint) == 0)
                .Select(folder => folder.FullName)
                .ToList();
        }
        catch (IOException)
        {
            return [];
        }
        catch (UnauthorizedAccessException)
        {
            return [];
        }
    }
    #endregion

    private sealed record BrowserDefinition(string Name, string ProcessName, string ProfilesPath, bool IsFirefox);
}
