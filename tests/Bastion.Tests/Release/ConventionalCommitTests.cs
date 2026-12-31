using Bastion.Release.Enums;
using Bastion.Release.Models;
using Bastion.Release.Services;

namespace Bastion.Tests.Release;

/// <summary>
/// Commit messages become versions: a feature raises the minor number, a fix the patch
/// number and a breaking change the major number; other types release nothing.
/// </summary>
public sealed class ConventionalCommitTests
{
    #region Public Methods
    [Fact]
    public void ASubjectGivesTypeScopeAndDescription()
    {
        ConventionalCommit? commit = ConventionalCommitParser.Parse("abc", "feat(home): suggestions card\n\nLonger body.");

        Assert.NotNull(commit);
        Assert.Equal(("feat", "home", "suggestions card", false), (commit.Type, commit.Scope, commit.Description, commit.IsBreaking));
        Assert.Null(ConventionalCommitParser.Parse("abc", "fix: crash on start")!.Scope);
    }

    [Fact]
    public void AnExclamationMarkOrABreakingFooterMarksABreakingChange()
    {
        Assert.True(ConventionalCommitParser.Parse("a", "feat(app)!: new settings file")!.IsBreaking);
        Assert.True(ConventionalCommitParser.Parse("b", "refactor!: drop the old agent")!.IsBreaking);
        Assert.True(ConventionalCommitParser.Parse("c", "fix: journal format\r\n\r\nBREAKING CHANGE: old journals are not read")!.IsBreaking);
        Assert.True(ConventionalCommitParser.Parse("d", "fix: journal format\n\nBREAKING-CHANGE: old journals are not read")!.IsBreaking);
        Assert.False(ConventionalCommitParser.Parse("e", "fix: mention BREAKING CHANGE: in the subject only")!.IsBreaking);
    }

    [Theory]
    [InlineData("Merge branch 'main' into feature")]
    [InlineData("Update README.md")]
    [InlineData("feat:missing space")]
    [InlineData("feat(): empty scope")]
    [InlineData("")]
    public void AMessageOutsideTheFormIsNotAConventionalCommit(string message)
    {
        Assert.Null(ConventionalCommitParser.Parse("abc", message));
    }

    [Fact]
    public void TheLargestBumpWins()
    {
        SemanticVersion current = new SemanticVersion(0, 1, 0);

        Assert.Equal(new SemanticVersion(0, 1, 1), VersionCalculator.Next(current, [Commit("fix"), Commit("docs")]));
        Assert.Equal(new SemanticVersion(0, 1, 1), VersionCalculator.Next(current, [Commit("perf")]));
        Assert.Equal(new SemanticVersion(0, 2, 0), VersionCalculator.Next(current, [Commit("fix"), Commit("feat"), Commit("test")]));
        Assert.Equal(new SemanticVersion(1, 0, 0), VersionCalculator.Next(current, [Commit("feat"), Commit("chore") with { IsBreaking = true }]));
        Assert.Equal(new SemanticVersion(2, 0, 0), VersionCalculator.Next(new SemanticVersion(1, 4, 2), [Commit("fix") with { IsBreaking = true }]));
    }

    [Fact]
    public void TheFirstReleaseTakesTheConfiguredVersionAsItIs()
    {
        SemanticVersion configured = new SemanticVersion(0, 3, 1);

        Assert.Equal(configured, VersionCalculator.First(configured, [Commit("feat"), Commit("fix")], false));
        Assert.Equal(configured, VersionCalculator.First(configured, [Commit("fix") with { IsBreaking = true }], false));
        Assert.Null(VersionCalculator.First(configured, [Commit("docs"), Commit("test")], false));
    }

    [Fact]
    public void AFirstReleaseWithWrittenNotesNeedsNoFeatureOrFixCommit()
    {
        SemanticVersion configured = new SemanticVersion(0, 5, 0);

        Assert.Equal(configured, VersionCalculator.First(configured, [], true));
        Assert.Equal(configured, VersionCalculator.First(configured, [Commit("docs")], true));
        Assert.Null(VersionCalculator.First(configured, [], false));
    }

    [Fact]
    public void CommitsWithoutAFeatureFixOrBreakingChangeReleaseNothing()
    {
        Assert.Equal(ReleaseBump.None, VersionCalculator.BumpOf([Commit("docs"), Commit("test"), Commit("ci"), Commit("chore")]));
        Assert.Null(VersionCalculator.Next(new SemanticVersion(0, 2, 0), [Commit("docs")]));
        Assert.Null(VersionCalculator.Next(new SemanticVersion(0, 2, 0), []));
    }

    [Fact]
    public void AChosenVersionMustComeAfterTheLastRelease()
    {
        SemanticVersion last = new SemanticVersion(0, 12, 0);

        Assert.Equal(new SemanticVersion(1, 0, 0), VersionCalculator.Chosen(last, new SemanticVersion(1, 0, 0)));
        Assert.Equal(new SemanticVersion(0, 12, 1), VersionCalculator.Chosen(last, new SemanticVersion(0, 12, 1)));
        Assert.Equal(new SemanticVersion(0, 5, 0), VersionCalculator.Chosen(null, new SemanticVersion(0, 5, 0)));
        Assert.Throws<InvalidOperationException>(() => VersionCalculator.Chosen(last, new SemanticVersion(0, 12, 0)));
        Assert.Throws<InvalidOperationException>(() => VersionCalculator.Chosen(last, new SemanticVersion(0, 9, 5)));
    }

    [Theory]
    [InlineData("0.1.0", 0, 1, 0)]
    [InlineData("v2.10.3", 2, 10, 3)]
    [InlineData(" 1.0.0 ", 1, 0, 0)]
    public void AVersionIsReadWithOrWithoutTheVPrefix(string text, int major, int minor, int patch)
    {
        SemanticVersion? version = SemanticVersion.TryParse(text);

        Assert.Equal(new SemanticVersion(major, minor, patch), version);
        Assert.Equal($"{major}.{minor}.{patch}", version!.ToString());
    }

    [Theory]
    [InlineData("1.0")]
    [InlineData("1.0.0-beta")]
    [InlineData("v1.x.0")]
    [InlineData(null)]
    public void AnythingElseIsNotAVersion(string? text)
    {
        Assert.Null(SemanticVersion.TryParse(text));
    }
    #endregion

    #region Static Methods
    internal static ConventionalCommit Commit(string type, string? scope = null, string description = "change")
    {
        return new ConventionalCommit { Hash = Guid.NewGuid().ToString("N"), Type = type, Scope = scope, Description = description };
    }
    #endregion
}
