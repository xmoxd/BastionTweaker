using Bastion.Core.Enums;
using Bastion.Core.Models;
using Bastion.Core.Services;

namespace Bastion.Tests.Cleaning;

/// <summary>
/// How each clean mode narrows a plan, and how package references are read.
/// </summary>
public sealed class CleanSelectorTests
{
    #region Static Fields
    private static readonly CleanPlan plan = new CleanPlan
    {
        Id = "plan",
        Items =
        [
            Item(CleanItemKind.TemporaryEntry, @"C:\Temp\a.tmp", false),
            Item(CleanItemKind.BuildOutputFolder, @"C:\src\App\bin", false),
            Item(CleanItemKind.PackageVersion, @"C:\packages\old\1.0.0", true),
            Item(CleanItemKind.PackageVersion, @"C:\packages\used\2.0.0", false),
            Item(CleanItemKind.UnverifiedBuildOutput, @"C:\src\Orphan\bin", false)
        ]
    };
    #endregion

    #region Public Methods
    [Fact]
    public void QuickTakesTheSafeItemsOnly()
    {
        Assert.Equal([@"C:\Temp\a.tmp", @"C:\src\App\bin"], Paths(CleanSelector.Select(plan, CleanSelection.Quick)));
    }

    [Fact]
    public void FullAddsOnlySuggestedPackageVersions()
    {
        CleanPlan full = CleanSelector.Select(plan, CleanSelection.Full);

        Assert.Equal([@"C:\Temp\a.tmp", @"C:\src\App\bin", @"C:\packages\old\1.0.0"], Paths(full));
        Assert.Equal(3 * 100, full.TotalSizeOnDisk);
    }

    [Fact]
    public void FullNeverTakesUnconfirmedBuildOutputEvenIfMarkedSuggested()
    {
        CleanPlan marked = new CleanPlan { Id = "plan", Items = [Item(CleanItemKind.UnverifiedBuildOutput, @"C:\src\Orphan\bin", true)] };

        Assert.Empty(CleanSelector.Select(marked, CleanSelection.Full).Items);
    }

    [Fact]
    public void CustomTakesExactlyTheTickedItemsAndNothingThePlanDidNotOffer()
    {
        CleanPlan custom = CleanSelector.Select(plan, CleanSelection.Custom([@"C:\src\Orphan\bin\", @"c:\packages\USED\2.0.0", @"C:\Windows\Installer", @"C:\packages"]));

        Assert.Equal([@"C:\packages\used\2.0.0", @"C:\src\Orphan\bin"], Paths(custom));
    }

    [Fact]
    public void PackageReferencesAreReadAsLowerCaseFolderNamesAndProjectsAreLeftOut()
    {
        HashSet<string> packages = [];
        using MemoryStream assets = new MemoryStream("{\"libraries\":{\"Newtonsoft.Json/13.0.3\":{\"type\":\"package\"},\"MyLib/1.0.0\":{\"type\":\"project\"},\"NoVersion\":{}}}"u8.ToArray());

        Assert.True(ProjectAssetsReader.AddPackages(assets, packages));

        Assert.Equal(["newtonsoft.json/13.0.3"], packages);
    }

    [Fact]
    public void AnUnreadableAssetsFileAddsNothing()
    {
        HashSet<string> packages = [];
        using MemoryStream assets = new MemoryStream("not json"u8.ToArray());

        Assert.False(ProjectAssetsReader.AddPackages(assets, packages));
        Assert.Empty(packages);
    }

    [Fact]
    public void AgeCountsTheNewerOfCreationAndWriteAndNeedsNinetyDays()
    {
        DateTimeOffset now = new DateTimeOffset(2026, 12, 20, 12, 0, 0, TimeSpan.Zero);

        Assert.True(CleanRules.IsUnusedLongEnough(now.AddDays(-91), now));
        Assert.False(CleanRules.IsUnusedLongEnough(now.AddDays(-89), now));
    }
    #endregion

    #region Static Methods
    private static CleanPlanItem Item(CleanItemKind kind, string path, bool isSuggested)
    {
        return new CleanPlanItem { Kind = kind, Category = StorageCategory.NuGetCache, Path = path, AllowedRoot = Path.GetDirectoryName(path)!, ResolvedAllowedRoot = Path.GetDirectoryName(path)!, SizeOnDisk = 100, IsSuggested = isSuggested };
    }

    private static List<string> Paths(CleanPlan selected)
    {
        return selected.Items.Select(item => item.Path).ToList();
    }
    #endregion
}
