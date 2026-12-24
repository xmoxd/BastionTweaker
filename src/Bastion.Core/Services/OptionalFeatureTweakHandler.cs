using Bastion.Core.Enums;
using Bastion.Core.Interfaces;
using Bastion.Core.Models;

namespace Bastion.Core.Services;

/// <summary>
/// A Windows optional feature turned on or off. It applies only when the feature exists.
/// </summary>
public sealed class OptionalFeatureTweakHandler : ITweakOperationHandler
{
    #region Fields
    private readonly IOptionalFeatures features;
    #endregion

    #region Properties
    public TweakOperationKind Kind
    {
        get
        {
            return TweakOperationKind.OptionalFeature;
        }
    }
    #endregion

    public OptionalFeatureTweakHandler(IOptionalFeatures features)
    {
        this.features = features;
    }

    #region Public Methods
    public bool IsApplicable(TweakOperation operation)
    {
        return features.IsEnabled(operation.Target) != null;
    }

    public TweakValue? Read(TweakOperation operation)
    {
        bool? enabled = features.IsEnabled(operation.Target);
        return enabled == null ? null : new TweakValue(RegistryValueType.Text, enabled.Value ? TweakValueRules.Enabled : TweakValueRules.Disabled);
    }

    public void Write(TweakOperation operation, TweakValue? value)
    {
        features.SetEnabled(operation.Target, string.Equals(value?.Text, TweakValueRules.Enabled, StringComparison.Ordinal));
    }
    #endregion
}
