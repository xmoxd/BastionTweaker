using Bastion.Core.Models;

namespace Bastion.Core.Interfaces;

/// <summary>
/// The latest release of Bastion on GitHub.
/// </summary>
public interface IReleaseSource
{
    /// <summary>
    /// The latest release with a setup program for this PC, or null when there is none.
    /// Throws <see cref="Exceptions.UpdateException"/> when GitHub cannot be asked or its
    /// answer cannot be used.
    /// </summary>
    public Task<ReleaseInfo?> GetLatestAsync(CancellationToken cancellationToken);
}
