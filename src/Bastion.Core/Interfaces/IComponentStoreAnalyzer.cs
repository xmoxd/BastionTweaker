using Bastion.Core.Models;

namespace Bastion.Core.Interfaces;

/// <summary>
/// Measures the Windows component store the way Windows does. Throws
/// <see cref="InvalidOperationException"/> with an English message when the analysis
/// cannot run, for example without administrator rights.
/// </summary>
public interface IComponentStoreAnalyzer
{
    public Task<ComponentStoreAnalysis> AnalyzeAsync(CancellationToken cancellationToken);
}
