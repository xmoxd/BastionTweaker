using Bastion.Core.Enums;
using Bastion.Core.Interfaces;

namespace Bastion.Tests.Doubles;

/// <summary>
/// The scheduled tasks as a set, recording every call.
/// </summary>
public sealed class FakeAutoScanScheduler : IAutoScanScheduler
{
    #region Properties
    public HashSet<AutoScanTrigger> Registered { get; } = [];

    public List<string> Calls { get; } = [];
    #endregion

    #region Public Methods
    public bool IsRegistered(AutoScanTrigger trigger)
    {
        return Registered.Contains(trigger);
    }

    public void Register(AutoScanTrigger trigger)
    {
        Calls.Add($"register {trigger}");
        Registered.Add(trigger);
    }

    public void Remove(AutoScanTrigger trigger)
    {
        Calls.Add($"remove {trigger}");
        Registered.Remove(trigger);
    }

    public void RunNow(AutoScanTrigger trigger)
    {
        Calls.Add($"run {trigger}");
    }
    #endregion
}
