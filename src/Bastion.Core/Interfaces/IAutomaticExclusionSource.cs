namespace Bastion.Core.Interfaces;

/// <summary>
/// Paths excluded without the user asking, such as the repository the agent runs from.
/// </summary>
public interface IAutomaticExclusionSource
{
    public Task<IReadOnlyList<string>> GetExclusionsAsync(CancellationToken cancellationToken);
}
