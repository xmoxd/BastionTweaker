namespace Bastion.Core.Enums;

/// <summary>
/// The parts of Bastion that start with the app but that it can do without. Each starts on
/// its own; one that fails is recorded and shown, and the rest of the app carries on.
/// </summary>
public enum OptionalFeature
{
    GameSessions,

    HealthSnapshots,

    AutomaticScans,

    TweakChecks
}
