using Bastion.Release.Enums;
using Bastion.Release.Models;

namespace Bastion.Release.Services;

/// <summary>
/// The next version from the commits since the last release: a breaking change raises the
/// major number, a feature the minor number and a fix or performance change the patch
/// number. Other types, such as docs, test or chore, release nothing on their own. The first
/// release, before any tag, takes the version in Directory.Build.props as it is, and also
/// goes ahead without such a commit when its notes were written by hand. A version chosen
/// by hand, such as 1.0.0, replaces all of that, as long as it comes after the last release.
/// </summary>
public static class VersionCalculator
{
    #region Constants
    private const string Feature = "feat";
    private const string Fix = "fix";
    private const string Performance = "perf";
    #endregion

    #region Public Methods
    public static ReleaseBump BumpOf(IEnumerable<ConventionalCommit> commits)
    {
        ReleaseBump bump = ReleaseBump.None;

        foreach (ConventionalCommit commit in commits)
        {
            ReleaseBump next = BumpOf(commit);

            if (next > bump)
                bump = next;
        }

        return bump;
    }

    /// <summary>
    /// The version after the base, or null when no commit calls for a release.
    /// </summary>
    public static SemanticVersion? Next(SemanticVersion current, IEnumerable<ConventionalCommit> commits)
    {
        ReleaseBump bump = BumpOf(commits);

        if (bump == ReleaseBump.None)
            return null;

        return current.Bump(bump);
    }

    /// <summary>
    /// The first release: the configured version itself, or null when no commit calls for a
    /// release and no notes were written for it.
    /// </summary>
    public static SemanticVersion? First(SemanticVersion configured, IEnumerable<ConventionalCommit> commits, bool hasWrittenNotes)
    {
        if (hasWrittenNotes)
            return configured;

        return BumpOf(commits) == ReleaseBump.None ? null : configured;
    }

    /// <summary>
    /// A version chosen by hand for this release. It must come after the last release, so a
    /// typo cannot release an older or the same version again. Before the first release any
    /// version is accepted.
    /// </summary>
    public static SemanticVersion Chosen(SemanticVersion? lastRelease, SemanticVersion chosen)
    {
        if (lastRelease != null && !chosen.IsAfter(lastRelease))
            throw new InvalidOperationException($"The chosen version {chosen} must come after the last release, {lastRelease}.");

        return chosen;
    }
    #endregion

    #region Static Methods
    private static ReleaseBump BumpOf(ConventionalCommit commit)
    {
        if (commit.IsBreaking)
            return ReleaseBump.Major;

        if (string.Equals(commit.Type, Feature, StringComparison.Ordinal))
            return ReleaseBump.Minor;

        if (string.Equals(commit.Type, Fix, StringComparison.Ordinal) || string.Equals(commit.Type, Performance, StringComparison.Ordinal))
            return ReleaseBump.Patch;

        return ReleaseBump.None;
    }
    #endregion
}
