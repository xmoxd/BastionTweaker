using Bastion.Core.Enums;
using Bastion.Core.Interfaces;

namespace Bastion.App.SampleData;

/// <summary>
/// Automatic scans on the fictional PC: Bastion is not installed, and scheduled tasks
/// live in memory.
/// </summary>
public sealed class SampleInstall : IInstallLocation, IAutoScanScheduler, ISignInStart
{
    #region Fields
    private readonly HashSet<AutoScanTrigger> registered = [];
    private bool startsAtSignIn;
    #endregion

    #region Properties
    public string InstalledFolder
    {
        get
        {
            return @"C:\Program Files\Bastion Tweaker";
        }
    }
    #endregion

    #region Public Methods
    public bool IsInstalled()
    {
        return false;
    }

    public bool IsRunningInstalled()
    {
        return false;
    }

    public string? FindAgentProblem()
    {
        return null;
    }

    public bool IsRegistered(AutoScanTrigger trigger)
    {
        return registered.Contains(trigger);
    }

    public void Register(AutoScanTrigger trigger)
    {
        registered.Add(trigger);
    }

    public void Remove(AutoScanTrigger trigger)
    {
        registered.Remove(trigger);
    }

    public void RunNow(AutoScanTrigger trigger)
    {
    }

    public bool CanChange()
    {
        return false;
    }

    public bool IsOn()
    {
        return startsAtSignIn;
    }

    public void TurnOn()
    {
        startsAtSignIn = true;
    }

    public void TurnOff()
    {
        startsAtSignIn = false;
    }

    public void RemoveForEveryone()
    {
        startsAtSignIn = false;
    }
    #endregion
}
