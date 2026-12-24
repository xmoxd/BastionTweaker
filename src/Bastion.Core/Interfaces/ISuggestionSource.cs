using Bastion.Core.Models;

namespace Bastion.Core.Interfaces;

/// <summary>
/// Counts what the Home page suggests. Reading services, apps and startup entries takes a
/// moment, so callers read it away from the interface thread.
/// </summary>
public interface ISuggestionSource
{
    public SuggestionCounts Read();
}
