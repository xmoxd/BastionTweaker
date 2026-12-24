using Bastion.Core.Services;

namespace Bastion.Tests.Cleaning;

/// <summary>
/// How an excluded path matches: whole path segments only, without regard to letter case
/// or trailing separators. Excluding ...\artifacts never excludes ...\artifacts2.
/// </summary>
public sealed class ExclusionListTests
{
    #region Constants
    private const string Excluded = @"C:\Users\alex\source\repos\Contoso\artifacts";
    #endregion

    #region Public Methods
    [Theory]
    [InlineData(@"C:\Users\alex\source\repos\Contoso\artifacts", true)]
    [InlineData(@"C:\Users\alex\source\repos\Contoso\artifacts\", true)]
    [InlineData(@"C:\Users\alex\source\repos\Contoso\artifacts\bin\App\x.dll", true)]
    [InlineData(@"c:\users\ALEX\Source\Repos\CONTOSO\ARTIFACTS\bin", true)]
    [InlineData(@"C:\Users\alex\source\repos\Contoso\artifacts2", false)]
    [InlineData(@"C:\Users\alex\source\repos\Contoso\artifacts2\bin", false)]
    [InlineData(@"C:\Users\alex\source\repos\Contoso\artifact", false)]
    [InlineData(@"C:\Users\alex\source\repos\Contoso", false)]
    [InlineData(@"C:\Users\alex\source\repos\Contoso\other\artifacts", false)]
    public void APathIsExcludedOnlyWhenItIsTheExcludedPathOrInsideIt(string path, bool expected)
    {
        ExclusionList exclusions = new ExclusionList([Excluded]);

        Assert.Equal(expected, exclusions.IsExcluded(path));
    }

    [Theory]
    [InlineData(@"C:\Users\alex\source\repos\Contoso\artifacts\")]
    [InlineData(@"c:\USERS\alex\source\repos\contoso\ARTIFACTS")]
    [InlineData(@"C:\Users\alex\source\repos\Contoso\artifacts\\")]
    public void TheExclusionItselfIsMatchedWhateverItsCaseOrTrailingSeparators(string exclusion)
    {
        ExclusionList exclusions = new ExclusionList([exclusion]);

        Assert.True(exclusions.IsExcluded(@"C:\Users\alex\source\repos\Contoso\artifacts\bin"));
        Assert.False(exclusions.IsExcluded(@"C:\Users\alex\source\repos\Contoso\artifacts2\bin"));
        Assert.Equal(Excluded, exclusions.FindExcluding(@"C:\USERS\alex\source\repos\Contoso\Artifacts\bin"), ignoreCase: true);
    }

    [Theory]
    [InlineData(@"C:\Users\alex\source\repos\Contoso", true)]
    [InlineData(@"C:\Users\alex\source\repos\Contoso\artifacts\bin", true)]
    [InlineData(@"C:\Users\alex\source\repos\Contoso\artifacts2", false)]
    [InlineData(@"C:\Users\alex\source\repos\Contos", false)]
    public void OverlappingCountsAFolderThatHoldsTheExcludedPath(string path, bool expected)
    {
        ExclusionList exclusions = new ExclusionList([Excluded]);

        Assert.Equal(expected, exclusions.Overlaps(path));
    }

    [Fact]
    public void DuplicatesAndEmptyEntriesAreDropped()
    {
        ExclusionList exclusions = new ExclusionList([Excluded, Excluded.ToUpperInvariant() + @"\", " ", null]);

        Assert.Equal([Excluded], exclusions.Paths);
    }
    #endregion
}
