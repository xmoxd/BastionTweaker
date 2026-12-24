namespace Bastion.Core.Enums;

/// <summary>
/// When Windows starts a service. Automatic covers delayed start too.
/// </summary>
public enum ServiceStartType
{
    Automatic,

    Manual,

    /// <summary>
    /// Disabled: the service cannot start. The Services page calls it Off.
    /// </summary>
    Disabled
}
