using Bastion.Core.Interfaces;

namespace Bastion.Tests.Doubles;

/// <summary>
/// Automatic exclusions fixed by the test, so the repository the tests run from plays
/// no part.
/// </summary>
public sealed class FixedAutomaticExclusions : IAutomaticExclusionSource
{
    #region Fields
    private readonly IReadOnlyList<string> paths;
    #endregion

    public FixedAutomaticExclusions(IReadOnlyList<string> paths)
    {
        this.paths = paths;
    }

    #region Public Methods
    public Task<IReadOnlyList<string>> GetExclusionsAsync(CancellationToken cancellationToken)
    {
        return Task.FromResult(paths);
    }
    #endregion
}
