using System.Globalization;
using System.Text;
using Bastion.Agent.Enums;
using Bastion.Agent.Interfaces;
using Bastion.Agent.Serialization;
using Bastion.Core.Interfaces;
using Bastion.Core.Models;
using Bastion.Core.Services;
using Bastion.Windows.Cleaning;

namespace Bastion.Agent.Commands;

/// <summary>
/// "scan storage [--build-root &lt;folder&gt;]... [--exclude &lt;path&gt;]...": runs every
/// storage detector, the component store's DISM analysis included, leaves out findings
/// inside excluded paths (given here or kept in the exclusion list), and prints the report
/// as JSON on standard output, with progress on standard error. It only reads, so it runs without elevation too; the parts that need
/// administrator rights then appear as issues in the report.
/// </summary>
public sealed class ScanCommand : IAgentCommand
{
    #region Constants
    private const string StorageSubject = "storage";
    private const string NotElevatedNote = "Not elevated: the component store and folders of other accounts are reported as issues. Run elevated for a complete scan.";
    #endregion

    #region Static Fields
    private static readonly CompositeFormat unknownSubjectFormat = CompositeFormat.Parse("Unknown scan subject '{0}'. Use: scan storage [--build-root <folder>]... [--exclude <path>]...");
    private static readonly CompositeFormat unknownOptionFormat = CompositeFormat.Parse("Unknown option '{0}'.");
    private static readonly CompositeFormat progressFormat = CompositeFormat.Parse("[{0}/{1}] {2} done");
    private static readonly CompositeFormat finishedFormat = CompositeFormat.Parse("Scan finished in {0:0.0} s with {1} findings and {2} issues.");
    #endregion

    #region Fields
    private readonly StorageScanner scanner;
    private readonly IElevationService elevationService;
    private readonly IAgentConsole console;
    private readonly ExclusionResolver exclusionResolver;
    #endregion

    #region Properties
    public string Name
    {
        get
        {
            return "scan";
        }
    }

    public string Description
    {
        get
        {
            return "storage [--build-root <folder>]... [--exclude <path>]...  Report what uses disk space, as JSON. Changes nothing.";
        }
    }

    public bool RequiresElevation
    {
        get
        {
            return false;
        }
    }
    #endregion

    public ScanCommand(StorageScanner scanner, IElevationService elevationService, IAgentConsole console, ExclusionResolver exclusionResolver)
    {
        this.exclusionResolver = exclusionResolver;
        this.scanner = scanner;
        this.elevationService = elevationService;
        this.console = console;
    }

    #region Public Methods
    public async Task<AgentExitCode> ExecuteAsync(IReadOnlyList<string> arguments, CancellationToken cancellationToken)
    {
        if (arguments.Count == 0 || !string.Equals(arguments[0], StorageSubject, StringComparison.OrdinalIgnoreCase))
        {
            console.ErrorOutput.WriteLine(string.Format(CultureInfo.InvariantCulture, unknownSubjectFormat, arguments.Count == 0 ? string.Empty : arguments[0]));
            return AgentExitCode.UsageError;
        }

        StorageOptions? options = ParseOptions(arguments.Skip(1).ToList());

        if (options == null)
            return AgentExitCode.UsageError;

        ExclusionList exclusions = await exclusionResolver.ResolveAsync(options.Exclusions, cancellationToken);
        StorageScanRequest request = new StorageScanRequest { BuildRoots = options.BuildRoots, Exclusions = exclusions.Paths, MeasureComponentStore = true };

        if (!elevationService.IsProcessElevated())
            console.ErrorOutput.WriteLine(NotElevatedNote);

        ProgressWriter progress = new ProgressWriter(console.ErrorOutput);
        StorageScanReport report = await scanner.ScanAsync(request, progress, cancellationToken);

        console.Output.WriteLine(Serialize(report));
        console.ErrorOutput.WriteLine(string.Format(CultureInfo.InvariantCulture, finishedFormat, report.Elapsed.TotalSeconds, report.Findings.Count, report.Issues.Count));
        return AgentExitCode.Success;
    }
    #endregion

    #region Private Methods
    private StorageOptions? ParseOptions(List<string> options)
    {
        StorageOptions storageOptions = new StorageOptions();

        for (int index = 0; index < options.Count; index++)
        {
            OptionReadResult read = storageOptions.TryRead(options, ref index, console.ErrorOutput);

            if (read == OptionReadResult.Invalid)
                return null;

            if (read == OptionReadResult.NotRecognized)
            {
                console.ErrorOutput.WriteLine(string.Format(CultureInfo.InvariantCulture, unknownOptionFormat, options[index]));
                return null;
            }
        }

        return storageOptions;
    }
    #endregion

    #region Static Methods
    public static string Serialize(StorageScanReport report)
    {
        return AgentJson.Serialize(report, AgentJsonContext.Default.StorageScanReport);
    }
    #endregion

    /// <summary>
    /// Writes each progress report as it happens, on the detector's own thread. Unlike
    /// <see cref="Progress{T}"/>, which posts to the thread pool, every line is written
    /// before the scan returns, so none can follow the JSON or reach a closed writer.
    /// </summary>
    private sealed class ProgressWriter : IProgress<StorageScanProgress>
    {
        #region Fields
        private readonly TextWriter writer;
        #endregion

        public ProgressWriter(TextWriter writer)
        {
            this.writer = writer;
        }

        #region Public Methods
        public void Report(StorageScanProgress value)
        {
            // One line for each finished category; steps inside a category are not written.
            if (value.Step != null)
                return;

            lock (writer)
            {
                writer.WriteLine(string.Format(CultureInfo.InvariantCulture, progressFormat, value.CompletedCount, value.TotalCount, value.Category));
            }
        }
        #endregion
    }
}
