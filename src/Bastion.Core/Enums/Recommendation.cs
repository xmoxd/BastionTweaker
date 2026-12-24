namespace Bastion.Core.Enums;

/// <summary>
/// What Bastion suggests for a service or an app. The badge on each row shows it.
/// </summary>
public enum Recommendation
{
    /// <summary>
    /// Nothing is known either way: leave it as it is or change it, as you like.
    /// </summary>
    YourChoice,

    /// <summary>
    /// Protects the PC or keeps something you rely on working: leave it.
    /// </summary>
    Keep,

    /// <summary>
    /// A service that only needs to run while its app is in use: Manual is enough.
    /// </summary>
    StartWhenNeeded,

    /// <summary>
    /// A service this PC does not need.
    /// </summary>
    SafeToTurnOff,

    /// <summary>
    /// An app this PC does not seem to need.
    /// </summary>
    SuggestedToRemove
}
