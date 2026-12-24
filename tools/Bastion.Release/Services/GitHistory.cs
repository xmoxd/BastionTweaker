using System.Diagnostics;
using Bastion.Release.Models;

namespace Bastion.Release.Services;

/// <summary>
/// Reads the last release tag and the commits after it by running git in the repository.
/// </summary>
public sealed class GitHistory
{
    #region Constants
    private const string TagPattern = "v[0-9]*.[0-9]*.[0-9]*";
    private const char FieldSeparator = '\u001f';
    private const char RecordSeparator = '\u001e';
    #endregion

    #region Fields
    private readonly string repository;
    #endregion

    public GitHistory(string repository)
    {
        this.repository = repository;
    }

    #region Public Methods
    /// <summary>
    /// The newest vX.Y.Z tag reachable from HEAD, or null when there is none.
    /// </summary>
    public string? LastTag()
    {
        (int exitCode, string output) = Run(["describe", "--tags", "--abbrev=0", "--match", TagPattern]);
        return exitCode == 0 ? output.Trim() : null;
    }

    /// <summary>
    /// The conventional commits after the tag, or all of them when there is no tag, oldest first.
    /// </summary>
    public IReadOnlyList<ConventionalCommit> CommitsSince(string? tag)
    {
        List<string> arguments = ["log", "--reverse", "--format=%H%x1f%B%x1e"];

        if (tag != null)
            arguments.Add(tag + "..HEAD");

        (int exitCode, string output) = Run(arguments);

        if (exitCode != 0)
            throw new InvalidOperationException("git log failed: " + output.Trim());

        List<ConventionalCommit> commits = [];

        foreach (string record in output.Split(RecordSeparator, StringSplitOptions.RemoveEmptyEntries))
        {
            string[] fields = record.TrimStart('\r', '\n').Split(FieldSeparator, 2);

            if (fields.Length != 2)
                continue;

            ConventionalCommit? commit = ConventionalCommitParser.Parse(fields[0], fields[1]);

            if (commit != null)
                commits.Add(commit);
        }

        return commits;
    }
    #endregion

    #region Private Methods
    private (int ExitCode, string Output) Run(IReadOnlyList<string> arguments)
    {
        ProcessStartInfo start = new ProcessStartInfo("git")
        {
            WorkingDirectory = repository,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            UseShellExecute = false
        };

        foreach (string argument in arguments)
            start.ArgumentList.Add(argument);

        using Process process = Process.Start(start) ?? throw new InvalidOperationException("git could not be started.");
        Task<string> error = process.StandardError.ReadToEndAsync();
        string output = process.StandardOutput.ReadToEnd();
        process.WaitForExit();

        return (process.ExitCode, process.ExitCode == 0 ? output : error.Result);
    }
    #endregion
}
