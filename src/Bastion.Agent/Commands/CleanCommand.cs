using System.Globalization;
using System.Text;
using Bastion.Agent.Enums;
using Bastion.Agent.Interfaces;
using Bastion.Agent.Serialization;
using Bastion.Core.Enums;
using Bastion.Core.Interfaces;
using Bastion.Core.Models;
using Bastion.Core.Services;
using Bastion.Windows.Cleaning;

namespace Bastion.Agent.Commands;

/// <summary>
/// "clean storage [--plan] [--build-root &lt;folder&gt;]...": lists exactly what a clean
/// would delete, from the safe findings only, prints it as JSON and saves it. Planning
/// deletes nothing and is the default.
///
/// "clean storage --apply [&lt;plan id&gt;]": applies the latest plan, or the one named,
/// if it is less than ten minutes old, and prints the record of the run as JSON. Every
/// item is checked again as it is deleted; what fails a check is skipped and recorded.
///
/// "--exclude &lt;path&gt;", repeatable, adds to the kept exclusion list for one run. A
/// plan holds nothing that overlaps an exclusion, and applying it keeps the plan's
/// exclusions, the ones given then and the kept list.
///
/// Every run, planned, applied or refused, is written to the journal.
/// </summary>
public sealed class CleanCommand : IAgentCommand
{
    #region Constants
    private const string StorageSubject = "storage";
    private const string PlanOption = "--plan";
    private const string ApplyOption = "--apply";
    private const string OptionPrefix = "--";
    private const string NoPlanMessage = "There is no plan to apply. Make one with \"clean storage --plan\".";
    #endregion

    #region Static Fields
    private static readonly CompositeFormat unknownSubjectFormat = CompositeFormat.Parse("Unknown clean subject '{0}'. Use: clean storage [--plan] [--build-root <folder>]... [--exclude <path>]... or clean storage --apply [<plan id>] [--exclude <path>]...");
    private static readonly CompositeFormat repeatedOptionFormat = CompositeFormat.Parse("The option '{0}' is given more than once, or together with '{1}'.");
    private static readonly CompositeFormat unknownOptionFormat = CompositeFormat.Parse("Unknown option '{0}'.");
    private static readonly CompositeFormat invalidPlanIdFormat = CompositeFormat.Parse("'{0}' is not a plan id: a plan id is 32 lowercase hexadecimal characters.");
    private static readonly CompositeFormat noPlanWithIdFormat = CompositeFormat.Parse("There is no plan with the id {0}. Make one with \"clean storage --plan\".");
    private static readonly CompositeFormat plannedFormat = CompositeFormat.Parse("Plan {0}: {1} items, {2} files, {3} on disk. Nothing was deleted. Apply it within 10 minutes with \"clean storage --apply\".");
    private static readonly CompositeFormat appliedFormat = CompositeFormat.Parse("Applied plan {0}: {1} files, {2} folders and {3} links deleted, {4} freed, {5} skipped.");
    private static readonly CompositeFormat journalFailedFormat = CompositeFormat.Parse("The journal record could not be written: {0}");
    private static readonly CompositeFormat refusedFormat = CompositeFormat.Parse("Refused: {0}");
    #endregion

    #region Fields
    private readonly ICleanPlanner planner;
    private readonly ICleanPlanStore planStore;
    private readonly ICleanExecutor executor;
    private readonly ICleanJournal journal;
    private readonly ExclusionResolver exclusionResolver;
    private readonly TimeProvider timeProvider;
    private readonly IAgentConsole console;
    #endregion

    #region Properties
    public string Name
    {
        get
        {
            return "clean";
        }
    }

    public string Description
    {
        get
        {
            return "storage [--plan] [--build-root <folder>]... [--exclude <path>]...  List what a clean would delete (safe findings only), as JSON. Deletes nothing.\n"
                + "                          storage --apply [<plan id>] [--exclude <path>]...  Delete what the latest (or named) plan lists, if it is under 10 minutes old.";
        }
    }

    public bool RequiresElevation
    {
        get
        {
            return true;
        }
    }
    #endregion

    public CleanCommand(ICleanPlanner planner, ICleanPlanStore planStore, ICleanExecutor executor, ICleanJournal journal, ExclusionResolver exclusionResolver, TimeProvider timeProvider, IAgentConsole console)
    {
        this.planner = planner;
        this.planStore = planStore;
        this.executor = executor;
        this.journal = journal;
        this.exclusionResolver = exclusionResolver;
        this.timeProvider = timeProvider;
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

        CleanRequest? request = ParseRequest(arguments.Skip(1).ToList());

        if (request == null)
            return AgentExitCode.UsageError;

        if (request.Apply)
            return await ApplyAsync(request.PlanId, request.Exclusions, cancellationToken);

        ExclusionList exclusions = await exclusionResolver.ResolveAsync(request.Exclusions, cancellationToken);
        return await PlanAsync(new StorageScanRequest { BuildRoots = request.BuildRoots, Exclusions = exclusions.Paths }, cancellationToken);
    }
    #endregion

    #region Private Methods
    private async Task<AgentExitCode> PlanAsync(StorageScanRequest request, CancellationToken cancellationToken)
    {
        DateTimeOffset startedAt = timeProvider.GetUtcNow();
        CleanPlan plan = await planner.CreatePlanAsync(request, cancellationToken);
        planStore.Save(plan);
        CleanRun run = new CleanRun { Id = NewRunId(), Mode = CleanMode.Plan, Outcome = CleanOutcome.Planned, StartedAt = startedAt, FinishedAt = timeProvider.GetUtcNow(), PlanId = plan.Id, Plan = plan };

        console.Output.WriteLine(AgentJson.Serialize(plan, AgentJsonContext.Default.CleanPlan));
        console.ErrorOutput.WriteLine(string.Format(CultureInfo.InvariantCulture, plannedFormat, plan.Id, plan.Items.Count, plan.TotalFileCount, SizeText.Format(plan.TotalSizeOnDisk)));
        return WriteJournal(run) ? AgentExitCode.Success : AgentExitCode.CommandFailed;
    }

    private async Task<AgentExitCode> ApplyAsync(string? planId, IReadOnlyList<string> exclusions, CancellationToken cancellationToken)
    {
        CleanPlan? plan = planId != null ? planStore.Load(planId) : planStore.LoadLatest();
        CleanRun run;

        if (plan == null)
        {
            DateTimeOffset now = timeProvider.GetUtcNow();
            string message = planId != null ? string.Format(CultureInfo.InvariantCulture, noPlanWithIdFormat, planId) : NoPlanMessage;
            run = new CleanRun { Id = NewRunId(), Mode = CleanMode.Apply, Outcome = CleanOutcome.Refused, StartedAt = now, FinishedAt = now, PlanId = planId, Message = message };
        }
        else
        {
            run = await executor.ApplyAsync(plan, exclusions, false, cancellationToken);
        }

        console.Output.WriteLine(AgentJson.Serialize(run, AgentJsonContext.Default.CleanRun));
        bool recorded = WriteJournal(run);

        if (run.Outcome == CleanOutcome.Refused)
        {
            console.ErrorOutput.WriteLine(string.Format(CultureInfo.InvariantCulture, refusedFormat, run.Message));
            return AgentExitCode.PlanRejected;
        }

        long files = run.Deleted.Sum(deletion => deletion.FileCount);
        long folders = run.Deleted.Sum(deletion => deletion.FolderCount);
        long links = run.Deleted.Sum(deletion => deletion.LinkCount);
        console.ErrorOutput.WriteLine(string.Format(CultureInfo.InvariantCulture, appliedFormat, run.PlanId, files, folders, links, SizeText.Format(run.BytesFreed), run.Skipped.Count));
        return recorded ? AgentExitCode.Success : AgentExitCode.CommandFailed;
    }

    /// <summary>
    /// Writes the run to the journal. A failure is reported but does not hide the run,
    /// which has already been printed.
    /// </summary>
    private bool WriteJournal(CleanRun run)
    {
        try
        {
            journal.Write(run);
            return true;
        }
        catch (IOException exception)
        {
            console.ErrorOutput.WriteLine(string.Format(CultureInfo.InvariantCulture, journalFailedFormat, exception.Message));
            return false;
        }
        catch (UnauthorizedAccessException exception)
        {
            console.ErrorOutput.WriteLine(string.Format(CultureInfo.InvariantCulture, journalFailedFormat, exception.Message));
            return false;
        }
    }

    private CleanRequest? ParseRequest(List<string> options)
    {
        StorageOptions storageOptions = new StorageOptions();
        string? modeOption = null;
        string? planId = null;

        for (int index = 0; index < options.Count; index++)
        {
            string option = options[index];

            if (string.Equals(option, PlanOption, StringComparison.OrdinalIgnoreCase) || string.Equals(option, ApplyOption, StringComparison.OrdinalIgnoreCase))
            {
                if (modeOption != null)
                {
                    console.ErrorOutput.WriteLine(string.Format(CultureInfo.InvariantCulture, repeatedOptionFormat, option, modeOption));
                    return null;
                }

                modeOption = option;
                bool isApply = string.Equals(option, ApplyOption, StringComparison.OrdinalIgnoreCase);

                if (isApply && index + 1 < options.Count && !options[index + 1].StartsWith(OptionPrefix, StringComparison.Ordinal))
                {
                    index++;
                    planId = options[index];

                    if (!CleanPlanStore.IsValidId(planId))
                    {
                        console.ErrorOutput.WriteLine(string.Format(CultureInfo.InvariantCulture, invalidPlanIdFormat, planId));
                        return null;
                    }
                }

                continue;
            }

            OptionReadResult read = storageOptions.TryRead(options, ref index, console.ErrorOutput);

            if (read == OptionReadResult.Invalid)
                return null;

            if (read == OptionReadResult.NotRecognized)
            {
                console.ErrorOutput.WriteLine(string.Format(CultureInfo.InvariantCulture, unknownOptionFormat, option));
                return null;
            }
        }

        bool apply = string.Equals(modeOption, ApplyOption, StringComparison.OrdinalIgnoreCase);

        // An applied plan keeps the build roots it was made with.
        if (apply && storageOptions.BuildRoots.Count > 0)
        {
            console.ErrorOutput.WriteLine(string.Format(CultureInfo.InvariantCulture, unknownOptionFormat, StorageOptions.BuildRootOption));
            return null;
        }

        return new CleanRequest(apply, planId, storageOptions.BuildRoots, storageOptions.Exclusions);
    }
    #endregion

    #region Static Methods
    private static string NewRunId()
    {
        return Guid.NewGuid().ToString("N");
    }
    #endregion

    private sealed record CleanRequest(bool Apply, string? PlanId, IReadOnlyList<string> BuildRoots, IReadOnlyList<string> Exclusions);
}
