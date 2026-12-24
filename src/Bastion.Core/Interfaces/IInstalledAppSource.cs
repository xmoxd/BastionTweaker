using Bastion.Core.Models;

namespace Bastion.Core.Interfaces;

/// <summary>
/// The desktop and Store apps installed on this PC, with when each was last used where
/// that is known.
/// </summary>
public interface IInstalledAppSource
{
    public IReadOnlyList<InstalledApp> ReadAll();
}
