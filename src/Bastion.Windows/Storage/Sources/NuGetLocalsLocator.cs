using System.ComponentModel;
using System.Text.RegularExpressions;
using Bastion.Core.Interfaces;
using Bastion.Core.Models;

namespace Bastion.Windows.Storage.Sources;

/// <summary>
/// Asks the .NET CLI for the NuGet folders with "dotnet nuget locals all --list". It runs
/// from the user profile so the user-level NuGet.Config applies, and in English so the
/// output can be parsed.
/// </summary>
public sealed partial class NuGetLocalsLocator : INuGetLocator
{
    #region Constants
    private const string DotNetCommand = "dotnet";
    #endregion

    #region Static Fields
    private static readonly string[] listArguments = ["nuget", "locals", "all", "--list"];
    private static readonly TimeSpan timeout = TimeSpan.FromMinutes(2);
    private static readonly Dictionary<string, string> englishEnvironment = new Dictionary<string, string>(StringComparer.Ordinal)
    {
        ["DOTNET_CLI_UI_LANGUAGE"] = "en",
        ["DOTNET_NOLOGO"] = "1",
        ["DOTNET_CLI_TELEMETRY_OPTOUT"] = "1",
        ["DOTNET_SKIP_FIRST_TIME_EXPERIENCE"] = "1"
    };
    #endregion

    #region Fields
    private readonly IProcessRunner processRunner;
    #endregion

    public NuGetLocalsLocator(IProcessRunner processRunner)
    {
        this.processRunner = processRunner;
    }

    #region Public Methods
    public async Task<IReadOnlyList<NuGetCacheLocation>> GetLocationsAsync(CancellationToken cancellationToken)
    {
        ProcessResult result;

        try
        {
            result = await processRunner.RunAsync(DotNetCommand, listArguments, englishEnvironment, Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), timeout, cancellationToken);
        }
        catch (Win32Exception exception)
        {
            throw new InvalidOperationException("The dotnet command was not found, so the NuGet folders are unknown.", exception);
        }

        if (result.ExitCode != 0)
            throw new InvalidOperationException($"'dotnet nuget locals all --list' failed with exit code {result.ExitCode}.");

        return Parse(result.Output);
    }
    #endregion

    #region Static Methods
    /// <summary>
    /// Reads lines of the form "global-packages: C:\Users\alex\.nuget\packages\".
    /// </summary>
    public static IReadOnlyList<NuGetCacheLocation> Parse(string output)
    {
        List<NuGetCacheLocation> locations = [];

        foreach (Match match in LocationLinePattern().Matches(output))
        {
            string path = match.Groups["path"].Value.Trim();

            if (Path.IsPathFullyQualified(path))
                locations.Add(new NuGetCacheLocation { Name = match.Groups["name"].Value, Path = path });
        }

        return locations;
    }

    [GeneratedRegex(@"^(?<name>[A-Za-z][A-Za-z-]*):\s*(?<path>\S.*?)\s*$", RegexOptions.Multiline | RegexOptions.CultureInvariant)]
    private static partial Regex LocationLinePattern();
    #endregion
}
