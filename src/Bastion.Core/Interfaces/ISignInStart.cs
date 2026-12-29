namespace Bastion.Core.Interfaces;

/// <summary>
/// Start when I sign in: a task that opens Bastion in the notification area after the
/// person signs in. Bastion needs administrator rights, which Windows' Run list does not
/// grant, so the task runs it with highest privileges, and for that it may start only the
/// installed copy, in a folder only administrators can change.
/// </summary>
public interface ISignInStart
{
    /// <summary>
    /// True when this copy can turn it on or off: it runs from the installed folder.
    /// </summary>
    public bool CanChange();

    public bool IsOn();

    public void TurnOn();

    public void TurnOff();

    /// <summary>
    /// Removes everyone's sign-in task, as uninstalling does.
    /// </summary>
    public void RemoveForEveryone();
}
