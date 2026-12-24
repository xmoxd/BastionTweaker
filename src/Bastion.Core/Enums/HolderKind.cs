namespace Bastion.Core.Enums;

/// <summary>
/// What holds a file: an app with a window, a process without one, or a Windows service.
/// </summary>
public enum HolderKind
{
    App,

    BackgroundProcess,

    Service
}
