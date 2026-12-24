namespace Bastion.Core.Enums;

public enum HistoryCategory
{
    Clean,
    Startup,
    Service,
    App,
    Tweak,
    Unlock,
    Vault,
    Subscription,

    /// <summary>
    /// A game session, or the repair of one that was interrupted.
    /// </summary>
    GameSession,

    /// <summary>
    /// A large file moved to another drive or to the Recycle Bin.
    /// </summary>
    LargeFiles
}
