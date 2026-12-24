using Bastion.Core.Models;

namespace Bastion.Core.Interfaces;

/// <summary>
/// Finds the account signed in to the desktop from the Windows shell's token. Per-user
/// changes (tweaks under the user's registry hive, startup entries for this user) go to
/// that account, never to the administrator who approved the prompt.
/// </summary>
public interface IDesktopUser
{
    /// <summary>
    /// Null when there is no Windows shell, as in a session without a desktop.
    /// </summary>
    public DesktopAccount? Find();
}
