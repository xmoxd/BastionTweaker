using Bastion.Release.Models;
using Bastion.Release.Services;
using Bastion.Tests.Fixtures;

namespace Bastion.Tests.Release;

/// <summary>
/// The release writes its notes under New, Improved and Fixed, adds them to the top of
/// CHANGELOG.md and sets the version in Directory.Build.props.
/// </summary>
public sealed class ReleaseFilesTests
{
    #region Constants
    private const string Props = "<Project>\n  <PropertyGroup Label=\"Versioning\">\n    <Version>0.1.0</Version>\n    <Product>Bastion</Product>\n  </PropertyGroup>\n</Project>\n";
    #endregion

    #region Public Methods
    [Fact]
    public void NotesListFeaturesImprovementsAndFixesAndLeaveTheRestOut()
    {
        string notes = ReleaseNotesWriter.Write(new SemanticVersion(0, 2, 0),
        [
            ConventionalCommitTests.Commit("fix", "app", "singular texts for counts of one"),
            ConventionalCommitTests.Commit("feat", "home", "suggestions card"),
            ConventionalCommitTests.Commit("docs", null, "readme"),
            ConventionalCommitTests.Commit("test", "clean", "more cases"),
            ConventionalCommitTests.Commit("perf", null, "faster scan"),
            ConventionalCommitTests.Commit("feat", null, "background tasks") with { IsBreaking = true }
        ]);

        Assert.Equal("Bastion Tweaker 0.2.0\n\n### New\n\n- Home: suggestions card.\n- **Breaking:** Background tasks.\n\n### Improved\n\n- Faster scan.\n\n### Fixed\n\n- App: singular texts for counts of one.\n", notes);
        Assert.Empty(ReleaseNotesShape.Problems(notes));
    }

    [Fact]
    public void NotesBuiltFromManyOrLongCommitsStillKeepTheShape()
    {
        List<ConventionalCommit> commits = [];

        for (int index = 0; index < 9; index++)
            commits.Add(ConventionalCommitTests.Commit(index % 2 == 0 ? "fix" : "feat", "clean", $"change number {index} that describes what it does in a great many words, far more than fit"));

        string notes = ReleaseNotesWriter.Write(new SemanticVersion(0, 7, 0), commits);

        Assert.Empty(ReleaseNotesShape.Problems(notes));
        Assert.Equal(ReleaseNotesShape.MaxBullets, notes.Split('\n').Count(line => line.StartsWith("- ", StringComparison.Ordinal)));
        Assert.True(notes.IndexOf("### New", StringComparison.Ordinal) < notes.IndexOf("### Fixed", StringComparison.Ordinal));
    }

    [Theory]
    [InlineData("Title\n\n### New\n\n- One thing.\n\n### Fixed\n\n- Another thing.\n", 0)]
    [InlineData("### New\n\n- No title line.\n", 1)]
    [InlineData("Title\n\nA paragraph that explains things.\n\n### New\n\n- One thing.\n", 1)]
    [InlineData("Title\n\n### New\n\n- One sentence. And then another.\n", 1)]
    [InlineData("Title\n\n### Added\n\n- A heading the shape does not have.\n", 3)]
    [InlineData("Title\n\n### Fixed\n\n- Fixed first.\n\n### New\n\n- New second.\n", 1)]
    [InlineData("Title\n\n### New\n\n- 1.\n- 2.\n- 3.\n- 4.\n- 5.\n- 6.\n- 7.\n", 1)]
    [InlineData("Title\n\n### New\n\n### Fixed\n\n- An empty section above.\n", 1)]
    [InlineData("Title only\n", 1)]
    public void NotesTakeOnlyTheShortShape(string notes, int problems)
    {
        Assert.Equal(problems, ReleaseNotesShape.Problems(notes).Count);
    }

    [Fact]
    public void TheWrittenNotesForTheLatestReleaseKeepTheShape()
    {
        string root = ResourceFileStrings.FindRepositoryRoot();
        string? notes = WrittenNotes.Read(root, new SemanticVersion(0, 6, 0));

        Assert.NotNull(notes);
        Assert.Empty(ReleaseNotesShape.Problems(notes));
    }

    [Fact]
    public void NotesWrittenByHandAreReadFromTheReleaseNotesFolder()
    {
        using TemporaryFolder folder = new TemporaryFolder();
        SemanticVersion version = new SemanticVersion(0, 5, 0);

        Assert.Equal("docs/release-notes/0.5.0.md", WrittenNotes.RelativePath(version));
        Assert.Null(WrittenNotes.Read(folder.Root, version));

        folder.WriteText(@"docs\release-notes\0.5.0.md", "  \r\n");
        Assert.Null(WrittenNotes.Read(folder.Root, version));

        folder.WriteText(@"docs\release-notes\0.5.0.md", "\r\n### Clean\r\n\r\n- Frees space safely.\r\n\r\n");
        Assert.Equal("### Clean\n\n- Frees space safely.\n", WrittenNotes.Read(folder.Root, version));
        Assert.Null(WrittenNotes.Read(folder.Root, new SemanticVersion(0, 5, 1)));
    }

    [Fact]
    public void NotesAreEmptyWhenNothingIsListed()
    {
        Assert.Equal(string.Empty, ReleaseNotesWriter.Write(new SemanticVersion(0, 2, 0), [ConventionalCommitTests.Commit("docs")]));
    }

    [Fact]
    public void TheFirstReleaseStartsTheChangelogAndLaterOnesGoOnTop()
    {
        string first = ChangelogWriter.AddRelease(null, "0.2.0", new DateOnly(2026, 12, 18), "### New\n\n- Home: suggestions card\n");

        Assert.StartsWith("# Changelog\n\n", first, StringComparison.Ordinal);
        Assert.EndsWith("## 0.2.0 - 2026-12-18\n\n### New\n\n- Home: suggestions card\n", first, StringComparison.Ordinal);

        string second = ChangelogWriter.AddRelease(first.Replace("\n", "\r\n", StringComparison.Ordinal), "0.2.1", new DateOnly(2027, 1, 5), "### Fixed\n\n- App: crash\n");

        int newer = second.IndexOf("## 0.2.1 - 2027-01-05", StringComparison.Ordinal);
        int older = second.IndexOf("## 0.2.0 - 2026-12-18", StringComparison.Ordinal);
        Assert.True(newer > 0 && newer < older);
        Assert.Contains("- App: crash\n\n## 0.2.0", second, StringComparison.Ordinal);
        Assert.Equal(second.IndexOf("# Changelog", StringComparison.Ordinal), second.LastIndexOf("# Changelog", StringComparison.Ordinal));
    }

    [Fact]
    public void TheVersionIsReadAndWrittenInDirectoryBuildProps()
    {
        Assert.Equal(new SemanticVersion(0, 1, 0), VersionFile.Read(Props));

        string written = VersionFile.Write(Props, new SemanticVersion(0, 2, 0));

        Assert.Equal(Props.Replace("0.1.0", "0.2.0", StringComparison.Ordinal), written);
        Assert.Throws<InvalidOperationException>(() => VersionFile.Write("<Project />", new SemanticVersion(1, 0, 0)));
    }
    #endregion
}
