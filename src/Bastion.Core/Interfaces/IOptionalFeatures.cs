namespace Bastion.Core.Interfaces;

/// <summary>
/// Windows optional features, by feature name.
/// </summary>
public interface IOptionalFeatures
{
    /// <summary>
    /// Null when the feature does not exist on this PC.
    /// </summary>
    public bool? IsEnabled(string featureName);

    public void SetEnabled(string featureName, bool enabled);
}
