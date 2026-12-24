using System.Management;
using Bastion.Core.Interfaces;

namespace Bastion.Windows.Gaming;

/// <summary>
/// Reads the antivirus products registered with Windows Security and returns the folders
/// their programs run from, so a game session leaves everything in them alone. Without the
/// Security Center (such as on Windows Server) there are none.
/// </summary>
public sealed class SecurityCenterProducts : ISecurityProductSource
{
    #region Constants
    private const string SecurityCenterNamespace = @"root\SecurityCenter2";
    private const string ProductQuery = "SELECT pathToSignedProductExe, pathToSignedReportingExe FROM AntiVirusProduct";
    #endregion

    #region Public Methods
    public IReadOnlyList<string> GetProductFolders()
    {
        List<string> folders = [];
        try
        {
            using ManagementObjectSearcher searcher = new ManagementObjectSearcher(SecurityCenterNamespace, ProductQuery);
            using ManagementObjectCollection results = searcher.Get();
            foreach (ManagementBaseObject result in results)
            {
                using (result)
                {
                    AddFolder(folders, result["pathToSignedProductExe"] as string);
                    AddFolder(folders, result["pathToSignedReportingExe"] as string);
                }
            }
        }
        catch (ManagementException)
        {
            return folders;
        }
        catch (UnauthorizedAccessException)
        {
            return folders;
        }

        return folders;
    }
    #endregion

    #region Static Methods
    private static void AddFolder(List<string> folders, string? programPath)
    {
        if (string.IsNullOrWhiteSpace(programPath))
            return;

        string expanded = Environment.ExpandEnvironmentVariables(programPath.Trim().Trim('"'));
        if (!Path.IsPathFullyQualified(expanded))
            return;

        string? folder = Path.GetDirectoryName(expanded);
        // A product registered from the Windows folder itself (Defender's reporting program)
        // must not protect all of Windows; Defender is in the catalog by name instead.
        if (folder == null || string.Equals(folder.TrimEnd('\\'), Environment.SystemDirectory.TrimEnd('\\'), StringComparison.OrdinalIgnoreCase) || string.Equals(folder.TrimEnd('\\'), Environment.GetFolderPath(Environment.SpecialFolder.Windows).TrimEnd('\\'), StringComparison.OrdinalIgnoreCase))
            return;
        if (!folders.Contains(folder, StringComparer.OrdinalIgnoreCase))
            folders.Add(folder);
    }
    #endregion
}
