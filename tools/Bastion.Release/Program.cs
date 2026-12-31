using System.Globalization;
using Bastion.Release.Models;
using Bastion.Release.Services;

namespace Bastion.Release;

/// <summary>
/// The release tool the Release workflow runs.
///
/// next                          prints the next version and its notes, and changes nothing.
/// prepare [--notes file]        also writes the notes to the file (relative to the current
///                               folder), the version to Directory.Build.props and the
///                               release to CHANGELOG.md.
///
/// Both take --repo (default: the current folder) and --date (default: today, UTC), and
/// --version X.Y.Z to choose the version by hand, for example for 1.0.0. A chosen version
/// must come after the last release and goes ahead whatever the commits are.
/// After a vX.Y.Z tag, the next version is worked out from the commits since it. Before the
/// first tag, the release takes the version in Directory.Build.props as it is. Notes written
/// by hand in docs/release-notes/X.Y.Z.md replace the ones built from the commits, and let a
/// first release go ahead without a feature or fix commit. Either way the notes must keep
/// the shape ReleaseNotesShape describes, or nothing is written. Exit code 2 means there is
/// nothing to release.
/// </summary>
public static class Program
{
    #region Constants
    private const int Success = 0;
    private const int Failure = 1;
    private const int NothingToRelease = 2;
    private const string NextCommand = "next";
    private const string PrepareCommand = "prepare";
    private const string RepoOption = "--repo";
    private const string NotesOption = "--notes";
    private const string DateOption = "--date";
    private const string VersionOption = "--version";
    private const string PropsFile = "Directory.Build.props";
    private const string ChangelogFile = "CHANGELOG.md";
    private const string GitHubOutput = "GITHUB_OUTPUT";
    #endregion

    #region Public Methods
    public static int Main(string[] args)
    {
        if (args.Length == 0 || (args[0] != NextCommand && args[0] != PrepareCommand))
        {
            Console.Error.WriteLine("Usage: Bastion.Release next|prepare [--repo path] [--notes file] [--date yyyy-MM-dd] [--version X.Y.Z]");
            return Failure;
        }

        try
        {
            return Run(args[0], Options(args.Skip(1).ToArray()));
        }
        catch (Exception exception) when (exception is IOException || exception is InvalidOperationException || exception is UnauthorizedAccessException || exception is FormatException)
        {
            Console.Error.WriteLine(exception.Message);
            return Failure;
        }
    }
    #endregion

    #region Static Methods
    private static int Run(string command, Dictionary<string, string> options)
    {
        string repository = Path.GetFullPath(options.GetValueOrDefault(RepoOption, "."));
        DateOnly date = options.TryGetValue(DateOption, out string? dateText) ? DateOnly.ParseExact(dateText, "yyyy-MM-dd", CultureInfo.InvariantCulture) : DateOnly.FromDateTime(DateTime.UtcNow);
        string propsPath = Path.Join(repository, PropsFile);
        string props = File.ReadAllText(propsPath);
        GitHistory history = new GitHistory(repository);
        string? tag = history.LastTag();
        SemanticVersion current = SemanticVersion.TryParse(tag) ?? VersionFile.Read(props) ?? throw new InvalidOperationException("No release tag and no Version in Directory.Build.props.");
        IReadOnlyList<ConventionalCommit> commits = history.CommitsSince(tag);
        SemanticVersion? next;

        if (options.TryGetValue(VersionOption, out string? chosenText))
        {
            SemanticVersion chosen = SemanticVersion.TryParse(chosenText) ?? throw new FormatException($"'{chosenText}' is not a version like 1.0.0.");
            next = VersionCalculator.Chosen(tag == null ? null : current, chosen);
        }
        else
        {
            next = tag == null ? VersionCalculator.First(current, commits, WrittenNotes.Read(repository, current) != null) : VersionCalculator.Next(current, commits);
        }

        if (next == null)
        {
            Console.Error.WriteLine($"Nothing to release since {tag ?? current.ToString()}: no feat, fix, perf or breaking commits, and no {WrittenNotes.RelativePath(current)}.");
            return NothingToRelease;
        }

        string notes = WrittenNotes.Read(repository, next) ?? ReleaseNotesWriter.Write(next, commits);
        IReadOnlyList<string> shapeProblems = ReleaseNotesShape.Problems(notes);

        if (shapeProblems.Count > 0)
        {
            Console.Error.WriteLine($"The notes for {next} need a title line, then at most {ReleaseNotesShape.MaxBullets} bullet points of one short sentence each under New, Improved or Fixed. Fix {WrittenNotes.RelativePath(next)}:");

            foreach (string problem in shapeProblems)
                Console.Error.WriteLine("  " + problem);

            return Failure;
        }

        if (command == NextCommand)
        {
            Console.WriteLine(next);
            Console.WriteLine();
            Console.Write(notes);
            return Success;
        }

        // The notes are written first, so a wrong notes path fails before anything in the
        // repository changes.
        if (options.TryGetValue(NotesOption, out string? notesPath))
            File.WriteAllText(Path.GetFullPath(notesPath), notes);

        string changelogPath = Path.Join(repository, ChangelogFile);
        string? changelog = File.Exists(changelogPath) ? File.ReadAllText(changelogPath) : null;
        string updatedChangelog = ChangelogWriter.AddRelease(changelog, next.ToString(), date, notes);
        File.WriteAllText(propsPath, VersionFile.Write(props, next));
        File.WriteAllText(changelogPath, updatedChangelog);

        string? output = Environment.GetEnvironmentVariable(GitHubOutput);

        if (!string.IsNullOrEmpty(output))
            File.AppendAllText(output, $"version={next}\n");

        Console.WriteLine(next);
        return Success;
    }

    private static Dictionary<string, string> Options(string[] args)
    {
        Dictionary<string, string> options = new Dictionary<string, string>(StringComparer.Ordinal);

        for (int index = 0; index < args.Length; index++)
        {
            if (index + 1 >= args.Length || !args[index].StartsWith("--", StringComparison.Ordinal))
                throw new FormatException($"Unexpected argument '{args[index]}'.");

            options[args[index]] = args[index + 1];
            index++;
        }

        return options;
    }
    #endregion
}
