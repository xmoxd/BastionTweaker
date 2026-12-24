using System.Globalization;
using System.Text.RegularExpressions;
using Bastion.Core.Interfaces;
using Bastion.Core.Models;

namespace Bastion.Windows.Storage.Sources;

/// <summary>
/// Runs "DISM /English /Online /Cleanup-Image /AnalyzeComponentStore" and reads its
/// figures. DISM needs administrator rights; without them it exits with 740 and the
/// analyzer throws an <see cref="InvalidOperationException"/> that says so. DISM sizes use
/// 1024-based units.
/// </summary>
public sealed partial class DismComponentStoreAnalyzer : IComponentStoreAnalyzer
{
    #region Constants
    private const string DismFileName = "dism.exe";
    private const int ElevationRequiredExitCode = 740;
    private const string ExplorerSizeLabel = "Windows Explorer Reported Size of Component Store";
    private const string ActualSizeLabel = "Actual Size of Component Store";
    private const string SharedLabel = "Shared with Windows";
    private const string BackupsLabel = "Backups and Disabled Features";
    private const string CacheLabel = "Cache and Temporary Data";
    private const string LastCleanupLabel = "Date of Last Cleanup";
    private const string ReclaimablePackagesLabel = "Number of Reclaimable Packages";
    private const string CleanupRecommendedLabel = "Component Store Cleanup Recommended";
    private const string LabelSeparator = " : ";
    #endregion

    #region Static Fields
    private static readonly string[] analyzeArguments = ["/English", "/Online", "/Cleanup-Image", "/AnalyzeComponentStore"];
    private static readonly TimeSpan timeout = TimeSpan.FromMinutes(15);
    private static readonly Dictionary<string, long> unitSizes = new Dictionary<string, long>(StringComparer.OrdinalIgnoreCase)
    {
        ["bytes"] = 1,
        ["KB"] = 1024,
        ["MB"] = 1024 * 1024,
        ["GB"] = 1024L * 1024 * 1024,
        ["TB"] = 1024L * 1024 * 1024 * 1024
    };
    #endregion

    #region Fields
    private readonly IProcessRunner processRunner;
    #endregion

    public DismComponentStoreAnalyzer(IProcessRunner processRunner)
    {
        this.processRunner = processRunner;
    }

    #region Public Methods
    public async Task<ComponentStoreAnalysis> AnalyzeAsync(CancellationToken cancellationToken)
    {
        string dismPath = Path.Join(Environment.SystemDirectory, DismFileName);
        ProcessResult result = await processRunner.RunAsync(dismPath, analyzeArguments, new Dictionary<string, string>(StringComparer.Ordinal), null, timeout, cancellationToken);

        if (result.ExitCode == ElevationRequiredExitCode)
            throw new InvalidOperationException("Analyzing the component store needs administrator rights; run the scan elevated to include it.");

        if (result.ExitCode != 0)
            throw new InvalidOperationException($"DISM could not analyze the component store (exit code {result.ExitCode}).");

        return Parse(result.Output);
    }
    #endregion

    #region Static Methods
    /// <summary>
    /// Reads the "label : value" lines DISM prints. Throws when the actual size is missing,
    /// which means the output was not the analysis.
    /// </summary>
    public static ComponentStoreAnalysis Parse(string output)
    {
        Dictionary<string, string> values = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);

        foreach (string line in output.Split('\n'))
        {
            int separatorIndex = line.IndexOf(LabelSeparator, StringComparison.Ordinal);

            if (separatorIndex > 0)
                values[line.Substring(0, separatorIndex).Trim()] = line.Substring(separatorIndex + LabelSeparator.Length).Trim();
        }

        if (!values.ContainsKey(ActualSizeLabel))
            throw new InvalidOperationException("The DISM output did not contain the component store analysis.");

        return new ComponentStoreAnalysis
        {
            ExplorerReportedSize = ReadSize(values, ExplorerSizeLabel),
            ActualSize = ReadSize(values, ActualSizeLabel),
            SharedWithWindows = ReadSize(values, SharedLabel),
            BackupsAndDisabledFeatures = ReadSize(values, BackupsLabel),
            CacheAndTemporaryData = ReadSize(values, CacheLabel),
            LastCleanup = ReadDate(values, LastCleanupLabel),
            ReclaimablePackages = values.TryGetValue(ReclaimablePackagesLabel, out string? packages) && int.TryParse(packages, NumberStyles.Integer, CultureInfo.InvariantCulture, out int count) ? count : 0,
            CleanupRecommended = values.TryGetValue(CleanupRecommendedLabel, out string? recommended) && string.Equals(recommended, "Yes", StringComparison.OrdinalIgnoreCase)
        };
    }

    private static long ReadSize(Dictionary<string, string> values, string label)
    {
        if (!values.TryGetValue(label, out string? value))
            return 0;

        Match match = SizePattern().Match(value);

        if (!match.Success || !unitSizes.TryGetValue(match.Groups["unit"].Value, out long unitSize))
            return 0;

        string number = match.Groups["number"].Value;
        number = number.Contains('.', StringComparison.Ordinal) ? number.Replace(",", string.Empty, StringComparison.Ordinal) : number.Replace(',', '.');

        if (!decimal.TryParse(number, NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out decimal amount))
            return 0;

        return (long)Math.Round(amount * unitSize);
    }

    private static DateTimeOffset? ReadDate(Dictionary<string, string> values, string label)
    {
        if (!values.TryGetValue(label, out string? value))
            return null;

        if (DateTime.TryParse(value, CultureInfo.InvariantCulture, DateTimeStyles.AssumeLocal, out DateTime date))
            return new DateTimeOffset(date);

        return null;
    }

    [GeneratedRegex(@"^(?<number>[\d.,]+)\s*(?<unit>bytes|KB|MB|GB|TB)$", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex SizePattern();
    #endregion
}
