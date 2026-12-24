using System.Diagnostics;
using Bastion.Release.Models;
using Bastion.Release.Services;
using Bastion.Tests.Fixtures;

namespace Bastion.Tests.Release;

/// <summary>
/// The release reads the commits after the last vX.Y.Z tag, or every commit when there is
/// no tag yet, from a real repository.
/// </summary>
public sealed class GitHistoryTests : IDisposable
{
    #region Fields
    private readonly TemporaryFolder folder = new TemporaryFolder();
    #endregion

    public GitHistoryTests()
    {
        Git("init", "--quiet", "--initial-branch=main");
    }

    #region Public Methods
    [Fact]
    public void WithoutATagEveryConventionalCommitCountsOldestFirst()
    {
        Commit("feat(core): first");
        Commit("Update README.md");
        Commit("fix: second\n\nBREAKING CHANGE: the journal moved");

        GitHistory history = new GitHistory(folder.Root);

        Assert.Null(history.LastTag());
        IReadOnlyList<ConventionalCommit> commits = history.CommitsSince(null);
        Assert.Equal(["first", "second"], commits.Select(commit => commit.Description));
        Assert.Equal([false, true], commits.Select(commit => commit.IsBreaking));
    }

    [Fact]
    public void AfterATagOnlyTheNewerCommitsCount()
    {
        Commit("feat: released");
        Git("tag", "v0.2.0");
        Commit("fix(app): after the release");
        Commit("docs: notes");

        GitHistory history = new GitHistory(folder.Root);
        string? tag = history.LastTag();

        Assert.Equal("v0.2.0", tag);
        Assert.Equal(["fix", "docs"], history.CommitsSince(tag).Select(commit => commit.Type));
        Assert.Equal(new SemanticVersion(0, 2, 1), VersionCalculator.Next(SemanticVersion.TryParse(tag)!, history.CommitsSince(tag)));
    }
    #endregion

    #region Private Methods
    private void Commit(string message)
    {
        Git("-c", "user.name=Test", "-c", "user.email=test@example.invalid", "-c", "commit.gpgsign=false", "commit", "--quiet", "--allow-empty", "-m", message);
    }

    private void Git(params string[] arguments)
    {
        ProcessStartInfo start = new ProcessStartInfo("git") { WorkingDirectory = folder.Root, UseShellExecute = false, RedirectStandardOutput = true, RedirectStandardError = true };

        foreach (string argument in arguments)
            start.ArgumentList.Add(argument);

        using Process process = Process.Start(start)!;
        string error = process.StandardError.ReadToEnd();
        process.WaitForExit();
        Assert.True(process.ExitCode == 0, $"git {string.Join(' ', arguments)} failed: {error}");
    }
    #endregion

    #region Interface Implementations
    void IDisposable.Dispose()
    {
        ((IDisposable)folder).Dispose();
    }
    #endregion
}
