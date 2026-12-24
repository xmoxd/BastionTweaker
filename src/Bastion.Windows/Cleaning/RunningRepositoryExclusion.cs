using Bastion.Core.Interfaces;

namespace Bastion.Windows.Cleaning;

/// <summary>
/// Excludes the repository that contains the running agent, so Bastion never plans or
/// deletes its own build output or anything else in its own source tree.
///
/// Git is asked first for the top of the working tree. When git cannot answer (it is not
/// installed, Bastion runs elevated and does not run git, or git fails), the nearest
/// folder above the agent holding a .git entry, folder or file, is taken instead. An agent
/// outside any repository excludes nothing.
/// </summary>
public sealed class RunningRepositoryExclusion : IAutomaticExclusionSource
{
    #region Constants
    private const string GitEntryName = ".git";
    #endregion

    #region Fields
    private readonly IGitRepository gitRepository;
    private readonly string agentFolder;
    #endregion

    /// <summary>
    /// Creates the source for an agent running from <paramref name="agentFolder"/>.
    /// </summary>
    public RunningRepositoryExclusion(IGitRepository gitRepository, string agentFolder)
    {
        this.gitRepository = gitRepository;
        this.agentFolder = Path.TrimEndingDirectorySeparator(Path.GetFullPath(agentFolder));
    }

    #region Public Methods
    public async Task<IReadOnlyList<string>> GetExclusionsAsync(CancellationToken cancellationToken)
    {
        string? root = await gitRepository.FindRepositoryRootAsync(agentFolder, cancellationToken) ?? FindGitFolderAbove(agentFolder);

        if (root == null)
            return [];

        return [root];
    }
    #endregion

    #region Static Methods
    private static string? FindGitFolderAbove(string folder)
    {
        DirectoryInfo? directory = new DirectoryInfo(folder);

        while (directory != null)
        {
            string gitEntry = Path.Join(directory.FullName, GitEntryName);

            if (Directory.Exists(gitEntry) || File.Exists(gitEntry))
                return Path.TrimEndingDirectorySeparator(directory.FullName);

            directory = directory.Parent;
        }

        return null;
    }
    #endregion
}
