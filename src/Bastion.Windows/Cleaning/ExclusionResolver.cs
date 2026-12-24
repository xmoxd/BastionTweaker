using Bastion.Core.Interfaces;
using Bastion.Core.Services;

namespace Bastion.Windows.Cleaning;

/// <summary>
/// Puts together every exclusion that applies to a run: the paths given on the command
/// line (and, when applying, those the plan recorded), the kept exclusion list, and the
/// paths excluded automatically, such as the repository the agent runs from.
/// </summary>
public sealed class ExclusionResolver
{
    #region Fields
    private readonly IExclusionStore store;
    private readonly IAutomaticExclusionSource automaticSource;
    #endregion

    public ExclusionResolver(IExclusionStore store, IAutomaticExclusionSource automaticSource)
    {
        this.store = store;
        this.automaticSource = automaticSource;
    }

    #region Public Methods
    public async Task<ExclusionList> ResolveAsync(IEnumerable<string> extraPaths, CancellationToken cancellationToken)
    {
        IReadOnlyList<string> automaticPaths = await automaticSource.GetExclusionsAsync(cancellationToken);
        return new ExclusionList(extraPaths.Concat(store.Load()).Concat(automaticPaths));
    }
    #endregion
}
