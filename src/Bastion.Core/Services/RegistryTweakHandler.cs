using Bastion.Core.Enums;
using Bastion.Core.Interfaces;
using Bastion.Core.Models;

namespace Bastion.Core.Services;

/// <summary>
/// Registry value operations. The current user's root is the desktop user's hive, as
/// <see cref="IRegistryAccess"/> resolves it.
/// </summary>
public sealed class RegistryTweakHandler : ITweakOperationHandler
{
    #region Fields
    private readonly IRegistryAccess registry;
    #endregion

    #region Properties
    public TweakOperationKind Kind
    {
        get
        {
            return TweakOperationKind.RegistryValue;
        }
    }
    #endregion

    public RegistryTweakHandler(IRegistryAccess registry)
    {
        this.registry = registry;
    }

    #region Public Methods
    /// <summary>
    /// A value Windows will not let Bastion write cannot be turned on, so the tweak is not
    /// offered.
    /// </summary>
    public bool IsApplicable(TweakOperation operation)
    {
        return registry.CanWrite(operation.Root, operation.Target, operation.ValueName ?? string.Empty);
    }

    public TweakValue? Read(TweakOperation operation)
    {
        RegistryValueData? data = registry.ReadValue(operation.Root, operation.Target, operation.ValueName!);
        return data == null ? null : new TweakValue(data.Type, data.Text);
    }

    public void Write(TweakOperation operation, TweakValue? value)
    {
        if (value == null)
        {
            registry.DeleteValue(operation.Root, operation.Target, operation.ValueName!);
        }
        else
        {
            registry.WriteValue(operation.Root, operation.Target, operation.ValueName!, new RegistryValueData(operation.ValueType, value.Text));
        }
    }
    #endregion
}
