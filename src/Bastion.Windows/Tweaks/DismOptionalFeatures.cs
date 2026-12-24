using System.Text.RegularExpressions;
using Bastion.Core.Interfaces;
using Bastion.Core.Models;

namespace Bastion.Windows.Tweaks;

/// <summary>
/// Windows optional features through DISM: /Get-FeatureInfo reads the state in English,
/// /Enable-Feature and /Disable-Feature change it without restarting. Feature names are
/// plain names only, so nothing else can reach DISM's command line.
/// </summary>
public sealed partial class DismOptionalFeatures : IOptionalFeatures
{
    #region Static Fields
    private static readonly TimeSpan readTimeout = TimeSpan.FromMinutes(1);
    private static readonly TimeSpan changeTimeout = TimeSpan.FromMinutes(20);
    #endregion

    #region Fields
    private readonly IProcessRunner processRunner;
    #endregion

    public DismOptionalFeatures(IProcessRunner processRunner)
    {
        this.processRunner = processRunner;
    }

    #region Public Methods
    public bool? IsEnabled(string featureName)
    {
        ProcessResult result = Run(["/Online", "/English", "/Get-FeatureInfo", "/FeatureName:" + Checked(featureName)], readTimeout);

        if (result.ExitCode != 0)
            return null;

        Match state = StateLine().Match(result.Output);

        if (!state.Success)
            return null;

        return state.Groups[1].Value.StartsWith("Enable", StringComparison.OrdinalIgnoreCase);
    }

    public void SetEnabled(string featureName, bool enabled)
    {
        string action = enabled ? "/Enable-Feature" : "/Disable-Feature";
        ProcessResult result = Run(["/Online", "/English", action, "/FeatureName:" + Checked(featureName), "/NoRestart", "/Quiet"], changeTimeout);

        // 3010 means the change is done and waits for a restart.
        if (result.ExitCode != 0 && result.ExitCode != 3010)
            throw new InvalidOperationException($"DISM could not change the feature '{featureName}' (exit code {result.ExitCode}).");
    }
    #endregion

    #region Private Methods
    private ProcessResult Run(IReadOnlyList<string> arguments, TimeSpan timeout)
    {
        string dism = Path.Join(Environment.SystemDirectory, "dism.exe");
        return processRunner.RunAsync(dism, arguments, new Dictionary<string, string>(), null, timeout, CancellationToken.None).GetAwaiter().GetResult();
    }
    #endregion

    #region Static Methods
    private static string Checked(string featureName)
    {
        if (!FeatureName().IsMatch(featureName))
            throw new ArgumentException($"'{featureName}' is not a feature name.", nameof(featureName));

        return featureName;
    }

    [GeneratedRegex(@"^[A-Za-z0-9][A-Za-z0-9\-._]{0,99}$")]
    private static partial Regex FeatureName();

    [GeneratedRegex(@"^State\s*:\s*(\S+)", RegexOptions.Multiline)]
    private static partial Regex StateLine();
    #endregion
}
