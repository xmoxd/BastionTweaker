using Bastion.Core.Interfaces;

namespace Bastion.Tests.Doubles;

/// <summary>
/// Start when I sign in in memory, with a switch for whether this copy may change it and
/// one that makes turning it on fail.
/// </summary>
public sealed class FakeSignInStart : ISignInStart
{
    #region Properties
    public bool Available { get; set; } = true;

    public bool Refuses { get; set; }

    public bool On { get; set; }

    public List<string> Calls { get; } = [];
    #endregion

    #region Public Methods
    public bool CanChange()
    {
        return Available;
    }

    public bool IsOn()
    {
        return On;
    }

    public void TurnOn()
    {
        Calls.Add("on");

        if (Refuses)
            throw new InvalidOperationException("The sign-in task could not be created.");

        On = true;
    }

    public void TurnOff()
    {
        Calls.Add("off");
        On = false;
    }

    public void RemoveForEveryone()
    {
        Calls.Add("remove all");
        On = false;
    }
    #endregion
}
