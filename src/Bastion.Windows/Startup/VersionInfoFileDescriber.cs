using System.Diagnostics;
using Bastion.Core.Interfaces;
using Bastion.Core.Models;
using Bastion.Windows.Signing;

namespace Bastion.Windows.Startup;

/// <summary>
/// Reads a program's description and company from its version resource. When the
/// resource names no company, the organisation of a verified Authenticode signature
/// stands in for it: many signed services and Store apps ship without one.
/// </summary>
public sealed class VersionInfoFileDescriber : IFileDescriber
{
    #region Public Methods
    public FileDescription? Describe(string path)
    {
        if (!File.Exists(path))
            return null;

        try
        {
            FileVersionInfo info = FileVersionInfo.GetVersionInfo(path);
            string? description = Clean(info.FileDescription);
            string? company = Clean(info.CompanyName) ?? AuthenticodeSigner.GetVerifiedPublisher(path);
            return description == null && company == null ? null : new FileDescription(description, company);
        }
        catch (FileNotFoundException)
        {
            return null;
        }
    }
    #endregion

    #region Static Methods
    private static string? Clean(string? text)
    {
        string? trimmed = text?.Trim();
        return string.IsNullOrEmpty(trimmed) ? null : trimmed;
    }
    #endregion
}
