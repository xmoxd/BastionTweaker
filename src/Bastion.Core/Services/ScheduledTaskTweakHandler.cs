using Bastion.Core.Enums;
using Bastion.Core.Interfaces;
using Bastion.Core.Models;

namespace Bastion.Core.Services;

/// <summary>
/// A scheduled task turned on or off. It applies only when the task exists.
/// </summary>
public sealed class ScheduledTaskTweakHandler : ITweakOperationHandler
{
    #region Fields
    private readonly IScheduledTaskService tasks;
    #endregion

    #region Properties
    public TweakOperationKind Kind
    {
        get
        {
            return TweakOperationKind.ScheduledTask;
        }
    }
    #endregion

    public ScheduledTaskTweakHandler(IScheduledTaskService tasks)
    {
        this.tasks = tasks;
    }

    #region Public Methods
    public bool IsApplicable(TweakOperation operation)
    {
        return tasks.IsTaskEnabled(operation.Target) != null;
    }

    public TweakValue? Read(TweakOperation operation)
    {
        bool? enabled = tasks.IsTaskEnabled(operation.Target);
        return enabled == null ? null : new TweakValue(RegistryValueType.Text, enabled.Value ? TweakValueRules.Enabled : TweakValueRules.Disabled);
    }

    public void Write(TweakOperation operation, TweakValue? value)
    {
        tasks.SetEnabled(operation.Target, string.Equals(value?.Text, TweakValueRules.Enabled, StringComparison.Ordinal));
    }
    #endregion
}
