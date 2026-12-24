using System.ComponentModel;
using System.Text;
using Bastion.Core.Enums;
using Bastion.Core.Interfaces;
using Bastion.Core.Models;

namespace Bastion.Windows.Storage.Sources;

/// <summary>
/// Asks the git command line whether it tracks anything inside folders. Bastion never
/// reads a repository's index itself.
///
/// Folders are grouped by the working tree they sit in, found by looking up from each
/// folder for a .git entry; that look-up only reads the file system. Folders with no .git
/// above them are outside every repository and git is not run for them. For each working
/// tree git is run once, from its top folder, and lists the tracked files under any folder
/// with the same name as an asked folder (such as every bin and obj folder), so the command
/// stays short and the listing small. The answer for each folder is then read from that
/// listing. Repositories are asked a few at a time, and each call may take at most ten
/// seconds; a call that takes longer is stopped and its folders are
/// <see cref="GitTracking.TimedOut"/>.
///
/// A repository's own configuration can make git start other programs, so git is run
/// with care: by the full path found on PATH at start-up; with the Windows system folder
/// as its working folder and the repository passed with -C; with the repository's
/// file-system monitor and hooks switched off (-c core.fsmonitor=false -c core.hooksPath=);
/// with English messages, no prompts and no optional locks. Git always runs with the
/// signed-in user's own rights: the runner given here starts it with the user's
/// non-elevated token when Bastion is elevated, and when that is not possible git is not
/// run and the answer is <see cref="GitTracking.Failed"/>, so the folder goes to review.
///
/// The same care applies when git is asked for the top folder of a repository.
/// </summary>
public sealed class GitCommandRepository : IGitRepository
{
    #region Constants
    private const string NotRepositoryMessage = "not a git repository";
    private const string GitFolderName = ".git";
    private const char RecordSeparator = '\0';
    private const char GitSeparator = '/';
    private const int RepositoryParallelism = 4;
    #endregion

    #region Static Fields
    private static readonly TimeSpan timeout = TimeSpan.FromSeconds(10);

    private static readonly string[] safeOptions = ["-c", "core.fsmonitor=false", "-c", "core.hooksPath="];

    private static readonly Dictionary<string, string> gitEnvironment = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
    {
        ["LC_ALL"] = "C",
        ["LANGUAGE"] = "C",
        ["GIT_TERMINAL_PROMPT"] = "0",
        ["GIT_OPTIONAL_LOCKS"] = "0"
    };
    #endregion

    #region Fields
    private readonly IProcessRunner processRunner;
    private readonly string? gitPath;
    #endregion

    /// <summary>
    /// Creates the service for the git executable at <paramref name="gitPath"/>, a full
    /// path, or null when git is not installed. <paramref name="processRunner"/> must run
    /// programs with the user's own rights, such as <see cref="Processes.UserRightsProcessRunner"/>.
    /// </summary>
    public GitCommandRepository(IProcessRunner processRunner, string? gitPath)
    {
        this.processRunner = processRunner;
        this.gitPath = gitPath;
    }

    #region Public Methods
    public async Task<IReadOnlyList<GitTrackingResult>> GetTrackingAsync(IReadOnlyList<string> folders, CancellationToken cancellationToken)
    {
        GitTrackingResult[] results = new GitTrackingResult[folders.Count];

        if (gitPath == null)
        {
            Array.Fill(results, new GitTrackingResult { State = GitTracking.GitNotInstalled });
            return results;
        }

        Dictionary<string, List<int>> foldersByRoot = new Dictionary<string, List<int>>(StringComparer.OrdinalIgnoreCase);

        for (int index = 0; index < folders.Count; index++)
        {
            string? root = FindWorkingTreeRoot(folders[index]);

            if (root == null)
            {
                results[index] = new GitTrackingResult { State = GitTracking.NotInRepository };
                continue;
            }

            if (!foldersByRoot.TryGetValue(root, out List<int>? indexes))
            {
                indexes = [];
                foldersByRoot.Add(root, indexes);
            }

            indexes.Add(index);
        }

        ParallelOptions parallelOptions = new ParallelOptions { MaxDegreeOfParallelism = RepositoryParallelism, CancellationToken = cancellationToken };

        await Parallel.ForEachAsync(foldersByRoot, parallelOptions, async (repository, token) =>
        {
            List<string> repositoryFolders = repository.Value.Select(index => folders[index]).ToList();
            GitTrackingResult[] answers = await ListTrackedAsync(repository.Key, repositoryFolders, token);

            for (int position = 0; position < answers.Length; position++)
            {
                results[repository.Value[position]] = answers[position];
            }
        });

        return results;
    }

    public async Task<string?> FindRepositoryRootAsync(string folder, CancellationToken cancellationToken)
    {
        if (gitPath == null)
            return null;

        string[] arguments = [.. safeOptions, "-C", folder, "rev-parse", "--show-toplevel"];
        ProcessResult result;

        try
        {
            result = await processRunner.RunUtf8Async(gitPath, arguments, gitEnvironment, Environment.SystemDirectory, timeout, cancellationToken);
        }
        catch (Win32Exception)
        {
            return null;
        }
        catch (TimeoutException)
        {
            return null;
        }
        catch (InvalidOperationException)
        {
            return null;
        }

        string? root = FirstLine(result.Output);

        if (result.ExitCode != 0 || root == null || !Path.IsPathFullyQualified(root))
            return null;

        return Path.TrimEndingDirectorySeparator(Path.GetFullPath(root));
    }
    #endregion

    #region Private Methods
    /// <summary>
    /// Runs git once from the working tree's top folder and answers for each folder in it.
    /// </summary>
    private async Task<GitTrackingResult[]> ListTrackedAsync(string root, List<string> folders, CancellationToken cancellationToken)
    {
        List<string> relativeFolders = folders.Select(folder => ToGitPath(Path.GetRelativePath(root, folder))).ToList();
        string[] arguments = [.. safeOptions, "-C", root, "ls-files", "-z", "--cached", "--", .. CreatePathspecs(relativeFolders)];
        ProcessResult result;

        try
        {
            result = await processRunner.RunUtf8Async(gitPath!, arguments, gitEnvironment, Environment.SystemDirectory, timeout, cancellationToken);
        }
        catch (Win32Exception)
        {
            return Answer(folders, new GitTrackingResult { State = GitTracking.GitNotInstalled });
        }
        catch (TimeoutException exception)
        {
            return Answer(folders, new GitTrackingResult { State = GitTracking.TimedOut, Detail = exception.Message });
        }
        catch (InvalidOperationException exception)
        {
            return Answer(folders, new GitTrackingResult { State = GitTracking.Failed, Detail = exception.Message });
        }

        if (result.ExitCode != 0)
        {
            if (result.ErrorOutput.Contains(NotRepositoryMessage, StringComparison.OrdinalIgnoreCase))
                return Answer(folders, new GitTrackingResult { State = GitTracking.NotInRepository });

            return Answer(folders, new GitTrackingResult { State = GitTracking.Failed, Detail = FirstLine(result.ErrorOutput) ?? $"git exited with code {result.ExitCode}." });
        }

        string[] trackedFiles = result.Output.Split(RecordSeparator, StringSplitOptions.RemoveEmptyEntries);
        GitTrackingResult[] answers = new GitTrackingResult[folders.Count];

        for (int index = 0; index < folders.Count; index++)
        {
            string? trackedFile = FindTrackedFileIn(relativeFolders[index], trackedFiles);
            answers[index] = trackedFile == null ? new GitTrackingResult { State = GitTracking.Untracked } : new GitTrackingResult { State = GitTracking.Tracked, TrackedFile = ToFullPath(root, trackedFile) };
        }

        return answers;
    }
    #endregion

    #region Static Methods
    /// <summary>
    /// The nearest folder at or above the folder that holds a .git entry, a folder for an
    /// ordinary repository or a file for a worktree or submodule; null when there is none.
    /// </summary>
    private static string? FindWorkingTreeRoot(string folder)
    {
        DirectoryInfo? current = new DirectoryInfo(Path.GetFullPath(folder));

        while (current != null)
        {
            if (Path.Exists(Path.Join(current.FullName, GitFolderName)))
                return Path.TrimEndingDirectorySeparator(current.FullName);

            current = current.Parent;
        }

        return null;
    }

    /// <summary>
    /// Limits git's listing to files under folders with the asked folders' names, in any
    /// case and at any depth. When the top folder itself is asked about, everything is listed.
    /// </summary>
    private static List<string> CreatePathspecs(List<string> relativeFolders)
    {
        if (relativeFolders.Any(folder => folder.Length == 0))
            return [];

        return relativeFolders
            .Select(folder => folder[(folder.LastIndexOf(GitSeparator) + 1)..])
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .Select(name => $":(glob,icase)**/{EscapeGlob(name)}/**")
            .ToList();
    }

    private static string? FindTrackedFileIn(string relativeFolder, string[] trackedFiles)
    {
        if (relativeFolder.Length == 0)
            return trackedFiles.FirstOrDefault();

        string prefix = relativeFolder + GitSeparator;
        return trackedFiles.FirstOrDefault(file => file.StartsWith(prefix, StringComparison.OrdinalIgnoreCase));
    }

    private static GitTrackingResult[] Answer(List<string> folders, GitTrackingResult answer)
    {
        GitTrackingResult[] answers = new GitTrackingResult[folders.Count];
        Array.Fill(answers, answer);
        return answers;
    }

    /// <summary>
    /// A path relative to the top folder in git's form; the top folder itself is empty.
    /// </summary>
    private static string ToGitPath(string relativePath)
    {
        return relativePath == "." ? string.Empty : relativePath.Replace(Path.DirectorySeparatorChar, GitSeparator).TrimEnd(GitSeparator);
    }

    private static string EscapeGlob(string name)
    {
        StringBuilder escaped = new StringBuilder(name.Length);

        foreach (char character in name)
        {
            if (character is '*' or '?' or '[' or ']' or '\\')
                escaped.Append('\\');

            escaped.Append(character);
        }

        return escaped.ToString();
    }

    private static string ToFullPath(string root, string relativePath)
    {
        return Path.GetFullPath(Path.Join(root, relativePath.Replace(GitSeparator, Path.DirectorySeparatorChar)));
    }

    private static string? FirstLine(string text)
    {
        string? line = text.Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).FirstOrDefault();
        return string.IsNullOrEmpty(line) ? null : line;
    }
    #endregion
}
