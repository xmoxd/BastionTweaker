using System.Globalization;
using Bastion.Core.Enums;
using Bastion.Core.Models;
using Bastion.Presentation.Services;
using Bastion.Presentation.ViewModels;
using Bastion.Tests.Fixtures;

namespace Bastion.Tests.Presentation;

/// <summary>
/// After a clean, skipped items are grouped by reason instead of listed one by one, and the
/// result explains them in one sentence.
/// </summary>
public sealed class SkippedGroupWorkflowTests : IDisposable
{
    #region Constants
    private const string TempFolder = @"C:\Users\alex\AppData\Local\Temp";
    private const string BuildFolder = @"C:\Users\alex\source\repos\Contoso.Web\src\Contoso.Web\obj";
    private const int InUseCount = 823;
    private const int ChangedCount = 5;
    private const long Kilobyte = 1024L;
    #endregion

    #region Fields
    private readonly CultureInfo originalCulture = CultureInfo.CurrentCulture;
    private readonly List<string> opened = [];
    #endregion

    public SkippedGroupWorkflowTests()
    {
        CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo("en-US");
    }

    #region Public Methods
    [Fact]
    public void ManyInUseTemporaryFilesBecomeOneCollapsedGroupShownFiftyAtATime()
    {
        CleanResultsBuilder builder = CreateBuilder();
        CleanRun run = CreateRun(InUseCount, 0);

        CategoryGroupViewModel group = Assert.Single(builder.BuildSkippedGroups(run));

        Assert.Equal("In use by another program", group.Name);
        Assert.Equal("823 temporary files", group.CountText);
        Assert.Equal("823 KB", group.SizeText);
        Assert.False(group.IsExpanded);
        Assert.Equal(CategoryGroupViewModel.PageRowCount, group.Rows.Count);
        Assert.Equal("Show more", group.ShowAllText);
        Assert.True(group.ShowAllCommand.CanExecute(null));

        group.ShowAllCommand.Execute(null);

        Assert.Equal(2 * CategoryGroupViewModel.PageRowCount, group.Rows.Count);
        Assert.Equal(InUseCount, group.AllRows.Count);
        Assert.Equal("1 KB", group.Rows[0].SizeText);
    }

    [Fact]
    public void OneReasonIsExplainedInOneSentence()
    {
        CleanResultsBuilder builder = CreateBuilder();

        Assert.Equal("823 temporary files were in use and were left alone. Nothing marked for review was touched.", builder.BuildSkippedSentence(CreateRun(InUseCount, 0)));
        Assert.Equal("1 temporary file was in use and was left alone. Nothing marked for review was touched.", builder.BuildSkippedSentence(CreateRun(1, 0)));
        Assert.Equal("Nothing was skipped. Nothing marked for review was touched.", builder.BuildSkippedSentence(CreateRun(0, 0)));
    }

    [Fact]
    public void SeveralReasonsAreListedInOneSentenceAndGroupedSeparately()
    {
        CleanResultsBuilder builder = CreateBuilder();
        CleanRun run = CreateRun(InUseCount, ChangedCount);

        IReadOnlyList<CategoryGroupViewModel> groups = builder.BuildSkippedGroups(run);

        Assert.Equal(["In use by another program", "Changed since the scan"], groups.Select(group => group.Name));
        Assert.Equal("5 folders", groups[1].CountText);
        Assert.Equal("828 items were left alone: 823 temporary files were in use and 5 folders had changed since the scan. Nothing marked for review was touched.", builder.BuildSkippedSentence(run));
    }

    [Fact]
    public void FilesRemovedAtRestartAreSaidApartFromWhatWasLeftAlone()
    {
        CleanResultsBuilder builder = CreateBuilder();
        CleanRun inUse = CreateRun(2, 0);
        CleanRun run = new CleanRun { Id = inUse.Id, Mode = inUse.Mode, Outcome = inUse.Outcome, PlanId = inUse.PlanId, Plan = inUse.Plan, Skipped = [inUse.Skipped[0], new CleanSkip { Path = inUse.Skipped[1].Path, Reason = CleanSkipReason.RemovedAtRestart }] };

        Assert.Equal("1 temporary file was in use and was left alone. Nothing marked for review was touched. 1 temporary file in use will be removed when Windows restarts.", builder.BuildSkippedSentence(run));
        Assert.Equal(["In use by another program", "Will be removed when Windows restarts"], builder.BuildSkippedGroups(run).Select(group => group.Name).Order(StringComparer.Ordinal));
    }
    #endregion

    #region Private Methods
    private CleanResultsBuilder CreateBuilder()
    {
        return new CleanResultsBuilder(new DisplayFormatter(new ResourceFileStrings()), opened.Add);
    }
    #endregion

    #region Interface Implementations
    void IDisposable.Dispose()
    {
        CultureInfo.CurrentCulture = originalCulture;
    }
    #endregion

    #region Static Methods
    private static CleanRun CreateRun(int inUse, int changed)
    {
        List<CleanPlanItem> items = [];
        List<CleanSkip> skipped = [];

        for (int index = 0; index < inUse; index++)
        {
            string path = Path.Join(TempFolder, $"~DF{index:X4}.tmp");
            items.Add(new CleanPlanItem { Kind = CleanItemKind.TemporaryEntry, Category = StorageCategory.TemporaryFiles, Path = path, AllowedRoot = TempFolder, ResolvedAllowedRoot = TempFolder, SizeOnDisk = Kilobyte });
            skipped.Add(new CleanSkip { Path = path, Reason = CleanSkipReason.InUse });
        }

        for (int index = 0; index < changed; index++)
        {
            string path = BuildFolder + index.ToString(CultureInfo.InvariantCulture);
            items.Add(new CleanPlanItem { Kind = CleanItemKind.BuildOutputFolder, Category = StorageCategory.BuildOutput, Path = path, AllowedRoot = path, ResolvedAllowedRoot = path, IsFolder = true, SizeOnDisk = 100 * Kilobyte });
            skipped.Add(new CleanSkip { Path = path, Reason = CleanSkipReason.Changed });
        }

        CleanPlan plan = new CleanPlan { Id = "plan", Items = items };
        return new CleanRun { Id = "run", Mode = CleanMode.Apply, Outcome = CleanOutcome.Completed, PlanId = plan.Id, Plan = plan, Skipped = skipped };
    }
    #endregion
}
