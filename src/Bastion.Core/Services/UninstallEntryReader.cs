using System.Globalization;
using Bastion.Core.Enums;
using Bastion.Core.Models;

namespace Bastion.Core.Services;

/// <summary>
/// Turns Uninstall registry entries into the apps Apps lists, the way Settings does:
/// entries without a name or an uninstaller, system components, updates and entries that
/// can't be removed are left out.
/// </summary>
public static class UninstallEntryReader
{
    #region Constants
    private const string InstallDateFormat = "yyyyMMdd";
    private const long BytesPerKilobyte = 1024L;
    private const char IconIndexSeparator = ',';
    private const string IdPrefix = "Desktop:";
    #endregion

    #region Static Fields
    private static readonly string[] updateReleaseTypes = ["Update", "Hotfix", "Security Update", "Update Rollup", "Service Pack"];
    #endregion

    #region Static Methods
    /// <summary>
    /// The apps of the entries, one per name and version, sorted by name.
    /// </summary>
    public static IReadOnlyList<InstalledApp> ToApps(IEnumerable<UninstallEntry> entries)
    {
        return entries
            .Select(ToApp)
            .OfType<InstalledApp>()
            .DistinctBy(app => (app.Name.ToUpperInvariant(), app.Version))
            .OrderBy(app => app.Name, StringComparer.CurrentCultureIgnoreCase)
            .ToList();
    }

    public static InstalledApp? ToApp(UninstallEntry entry)
    {
        string? name = Clean(entry.DisplayName);
        string? uninstall = Clean(entry.UninstallString);

        if (name == null || uninstall == null || entry.SystemComponent || entry.NoRemove || Clean(entry.ParentKeyName) != null)
            return null;

        if (entry.ReleaseType != null && updateReleaseTypes.Contains(entry.ReleaseType.Trim(), StringComparer.OrdinalIgnoreCase))
            return null;

        return new InstalledApp
        {
            Id = IdPrefix + entry.Scope + ":" + entry.KeyName,
            Name = name,
            Publisher = Clean(entry.Publisher),
            Version = Clean(entry.DisplayVersion),
            Kind = AppKind.Desktop,
            InstallLocation = Clean(entry.InstallLocation?.Trim('"')),
            InstalledOn = ParseDate(entry.InstallDate),
            SizeBytes = entry.EstimatedSizeKilobytes > 0 ? entry.EstimatedSizeKilobytes * BytesPerKilobyte : null,
            IconPath = IconPathOf(entry.DisplayIcon),
            UninstallCommand = uninstall
        };
    }

    /// <summary>
    /// The file of a DisplayIcon value, without quotes or the icon index after a comma.
    /// </summary>
    public static string? IconPathOf(string? displayIcon)
    {
        string? icon = Clean(displayIcon);

        if (icon == null)
            return null;

        int separator = icon.LastIndexOf(IconIndexSeparator);

        if (separator > 0 && int.TryParse(icon[(separator + 1)..], NumberStyles.Integer, CultureInfo.InvariantCulture, out int _))
            icon = icon[..separator];

        return Clean(Environment.ExpandEnvironmentVariables(icon.Trim().Trim('"')));
    }

    private static DateOnly? ParseDate(string? text)
    {
        string? value = Clean(text);

        if (value != null && DateOnly.TryParseExact(value, InstallDateFormat, CultureInfo.InvariantCulture, DateTimeStyles.None, out DateOnly date))
            return date;

        return null;
    }

    private static string? Clean(string? text)
    {
        string? trimmed = text?.Trim();
        return string.IsNullOrEmpty(trimmed) ? null : trimmed;
    }
    #endregion
}
