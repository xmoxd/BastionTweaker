using Bastion.Core.Models;

namespace Bastion.Core.Interfaces;

/// <summary>
/// The tweaks Bastion turned on, with their previous values.
/// </summary>
public interface ITweakStateStore
{
    public IReadOnlyList<AppliedTweak> ReadAll();

    public void Save(AppliedTweak tweak);

    public void Remove(string tweakId);
}
