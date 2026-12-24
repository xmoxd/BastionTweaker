using Bastion.Core.Interfaces;

namespace Bastion.Tests.Doubles;

public sealed class FakeOptionalFeatures : IOptionalFeatures
{
    #region Properties
    public Dictionary<string, bool> Features { get; } = new Dictionary<string, bool>(StringComparer.OrdinalIgnoreCase);
    #endregion

    #region Public Methods
    public bool? IsEnabled(string featureName)
    {
        return Features.TryGetValue(featureName, out bool enabled) ? enabled : null;
    }

    public void SetEnabled(string featureName, bool enabled)
    {
        Features[featureName] = enabled;
    }
    #endregion
}
