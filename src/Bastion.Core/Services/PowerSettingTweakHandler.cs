using Bastion.Core.Enums;
using Bastion.Core.Interfaces;
using Bastion.Core.Models;

namespace Bastion.Core.Services;

/// <summary>
/// The hibernation file type: reduced keeps Fast Startup and drops full hibernation,
/// full brings both back. It applies only while hibernation is on.
/// </summary>
public sealed class PowerSettingTweakHandler : ITweakOperationHandler
{
    #region Constants
    private const string Reduced = "reduced";
    private const string Full = "full";
    #endregion

    #region Fields
    private readonly IPowerSettings powerSettings;
    #endregion

    #region Properties
    public TweakOperationKind Kind
    {
        get
        {
            return TweakOperationKind.PowerSetting;
        }
    }
    #endregion

    public PowerSettingTweakHandler(IPowerSettings powerSettings)
    {
        this.powerSettings = powerSettings;
    }

    #region Public Methods
    public bool IsApplicable(TweakOperation operation)
    {
        return powerSettings.IsHibernationEnabled() && powerSettings.IsHibernationAvailable();
    }

    public TweakValue? Read(TweakOperation operation)
    {
        string? type = powerSettings.ReadHibernationFileType();
        return type == null ? null : new TweakValue(RegistryValueType.Text, type);
    }

    public void Write(TweakOperation operation, TweakValue? value)
    {
        string type = value?.Text ?? Full;

        if (!string.Equals(type, Reduced, StringComparison.Ordinal) && !string.Equals(type, Full, StringComparison.Ordinal))
            throw new InvalidOperationException($"'{type}' is not a hibernation file type.");

        powerSettings.SetHibernationFileType(type);
    }
    #endregion
}
